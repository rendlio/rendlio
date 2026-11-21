using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3's raster cache: hit, miss, bypass, and what each key is composed of.
/// </summary>
/// <remarks>
/// The stored artefacts are real pdfium output rather than synthetic planes, because the property
/// that matters is that a hit returns what a miss would have: a cache serving nearly the right
/// pixels would move an SSIM in the fourth decimal, and RUBRIC §4's floor is at the fourth decimal.
/// </remarks>
public sealed class RasterCacheTests
{
    /// <summary>A key whose components are all distinguishable, so each one's effect is visible.</summary>
    private static CandidateRasterKey Candidate { get; } = new(
        "3f5ac821000000000000000000000000000000000000000000000000000000ab",
        "format=pdf deterministic=true culture=fr-FR reference-date=2000-01-01 font-profile=ofl-only system-fonts=false",
        "Rendlio Sheets",
        "1.0.0");

    [Fact]
    public void The_cache_root_is_runs_raster_cache_and_runs_is_git_ignored()
    {
        RasterCache.RootFor("/repo").Replace('\\', '/').ShouldBe("/repo/runs/raster-cache");

        // FS-13 §1.2 puts runs/ outside git, and .gitignore root-anchors it so the pattern cannot
        // swallow a source directory of the same name. A cache the nightly run wrote into a
        // committed tree would be the one artefact that could not be a CI artefact.
        string[] ignore =
        [
            .. File.ReadAllText(Path.Combine(HarnessFixturePaths.Root, ".gitignore"))
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split('\n')
                .Select(static line => line.Trim()),
        ];

        ignore.ShouldContain("/runs/");
    }

    [Fact]
    public void A_candidate_key_is_the_input_the_options_and_the_engine_version()
    {
        // FS-13 §3 step 1's own triple, in the order the sentence gives it. Asserted as a list
        // rather than through the digest, so a component silently dropped from the composition is
        // visible as itself and not as a hash that changed.
        Candidate.Components.ShouldBe(
        [
            Candidate.InputSha256,
            Candidate.CanonicalOptions,
            Candidate.EngineName,
            Candidate.EngineVersion,
        ]);

        Candidate.Kind.ShouldBe("candidate");
        RasterCache.Canonical(Candidate).ShouldBe(
            "candidate\0" + Candidate.InputSha256 + "\0" + Candidate.CanonicalOptions
            + "\0Rendlio Sheets\0" + Candidate.EngineVersion);
    }

    /// <summary>
    /// Every component of a candidate key moves the digest, one at a time.
    /// </summary>
    /// <remarks>
    /// The failure a content key exists to prevent is two different renders sharing one entry. A
    /// component that did not reach the digest would produce exactly that, and would look like a
    /// cache that was simply working well.
    /// </remarks>
    [Fact]
    public void Changing_any_one_component_of_a_candidate_key_changes_the_digest()
    {
        string baseline = RasterCache.Digest(Candidate);

        CandidateRasterKey[] moved = new[]
        {
            Candidate with { InputSha256 = Candidate.InputSha256[..63] + "cd" },
            Candidate with { CanonicalOptions = Candidate.CanonicalOptions.Replace("fr-FR", "en-US", StringComparison.Ordinal) },
            Candidate with { EngineName = "Some Competitor" },
            Candidate with { EngineVersion = "1.0.1" },
        };

        foreach (CandidateRasterKey key in moved)
        {
            RasterCache.Digest(key).ShouldNotBe(baseline, RasterCache.Canonical(key));
        }

        // And the digests are all different from each other, so no two components are being
        // concatenated into one slot.
        moved.Select(RasterCache.Digest).Distinct(StringComparer.Ordinal).Count().ShouldBe(moved.Length);
    }

    /// <summary>
    /// The two key kinds cannot collide even when their components happen to line up.
    /// </summary>
    /// <remarks>
    /// The kind enters the digest first, so an oracle key over <c>("a", "b")</c> and a candidate key
    /// that somehow produced the same two components are still two entries. Without it, a build
    /// string that looked like a hash would be enough.
    /// </remarks>
    [Fact]
    public void An_oracle_key_and_a_candidate_key_over_the_same_components_are_different_entries()
    {
        var oracle = new OracleRasterKey("16.0.19029.20144-MEC", Candidate.InputSha256);

        oracle.Kind.ShouldBe("oracle");
        oracle.Components.ShouldBe([oracle.OracleBuild, oracle.FileSha256]);
        RasterCache.Canonical(oracle).ShouldBe("oracle\0" + oracle.OracleBuild + "\0" + oracle.FileSha256);

        RasterCache.Digest(oracle).ShouldNotBe(
            RasterCache.Digest(new CandidateRasterKey(oracle.OracleBuild, oracle.FileSha256, string.Empty, string.Empty)));
    }

    /// <summary>
    /// An oracle key moves with the Excel build and with the file, and with nothing else.
    /// </summary>
    /// <remarks>
    /// No engine version and no options: nothing this repo builds produced the document, and keying
    /// an oracle raster on the candidate engine's version would invalidate every oracle raster on
    /// every engine build — the one entry in the cache that never has to move.
    /// </remarks>
    [Fact]
    public void An_oracle_key_is_the_build_and_the_file_and_nothing_else()
    {
        var pinned = new OracleRasterKey("16.0.19029.20144-MEC", Candidate.InputSha256);

        RasterCache.Digest(pinned with { OracleBuild = "16.0.19127.20222-MEC" })
            .ShouldNotBe(RasterCache.Digest(pinned));
        RasterCache.Digest(pinned with { FileSha256 = pinned.FileSha256[..63] + "cd" })
            .ShouldNotBe(RasterCache.Digest(pinned));

        pinned.Components.Count.ShouldBe(2);
    }

    [Fact]
    public void A_miss_rasterises_and_stores_and_the_next_lookup_is_a_hit_with_the_same_pixels()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            byte[] pdf = Committed(HarnessPairs.PageCountMismatch, HarnessPairs.OracleFileName);

            cache.Contains(Candidate).ShouldBeFalse();

            int rasterisations = 0;
            (RasterResult first, RasterCacheOutcome miss) = cache.GetOrAdd(Candidate, () =>
            {
                rasterisations++;
                return PdfRaster.Rasterise(pdf, "oracle.pdf");
            });

            miss.Disposition.ShouldBe(RasterCacheDisposition.Miss);
            miss.Key.ShouldBe(RasterCache.Digest(Candidate));
            rasterisations.ShouldBe(1);
            cache.Contains(Candidate).ShouldBeTrue();

            (RasterResult second, RasterCacheOutcome hit) = cache.GetOrAdd(Candidate, () =>
            {
                rasterisations++;
                return PdfRaster.Rasterise(pdf, "oracle.pdf");
            });

            hit.Disposition.ShouldBe(RasterCacheDisposition.Hit);
            hit.Key.ShouldBe(miss.Key);
            rasterisations.ShouldBe(1, "a hit must not rasterise");

            RasterDocument stored = second.Document.ShouldNotBeNull();
            RasterDocument produced = first.Document.ShouldNotBeNull();
            stored.PageCount.ShouldBe(produced.PageCount);

            for (int index = 0; index < produced.PageCount; index++)
            {
                stored.Pages[index].WidthPx.ShouldBe(produced.Pages[index].WidthPx);
                stored.Pages[index].HeightPx.ShouldBe(produced.Pages[index].HeightPx);
                stored.Pages[index].WidthPt.ShouldBe(produced.Pages[index].WidthPt, tolerance: 0.0001);
                stored.Pages[index].HeightPt.ShouldBe(produced.Pages[index].HeightPt, tolerance: 0.0001);
                stored.Pages[index].Rgb.ToArray().ShouldBe(produced.Pages[index].Rgb.ToArray(), "page " + index + " rgb");
                stored.Pages[index].Gray.ToArray().ShouldBe(produced.Pages[index].Gray.ToArray(), "page " + index + " gray");
            }
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// One entry says what produced it: the digest, the components, the resolution and the pages.
    /// </summary>
    /// <remarks>
    /// RUBRIC §1.3 requires every cited finding to be reproducible from the stored rasters, and a
    /// directory of PNGs named after a hash is not reproducible from anything. The manifest is what
    /// makes an entry auditable without the run that wrote it.
    /// </remarks>
    [Fact]
    public void An_entry_carries_a_manifest_naming_its_own_key_components_and_pages()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            byte[] pdf = Committed(HarnessPairs.PageCountMismatch, HarnessPairs.OracleFileName);
            cache.GetOrAdd(Candidate, () => PdfRaster.Rasterise(pdf, "oracle.pdf"));

            string digest = RasterCache.Digest(Candidate);
            string entry = Path.Combine(temp.FullName, digest[..2], digest);
            Directory.Exists(entry).ShouldBeTrue(entry);

            using var manifest = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(entry, RasterCache.ManifestFileName)));

            manifest.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(RasterCache.ManifestSchemaVersion);
            manifest.RootElement.GetProperty("kind").GetString().ShouldBe("candidate");
            manifest.RootElement.GetProperty("key").GetString().ShouldBe(digest);
            manifest.RootElement.GetProperty("dpi").GetInt32().ShouldBe(RasterConstants.Dpi);
            manifest.RootElement
                .GetProperty("keyComponents")
                .EnumerateArray()
                .Select(static component => component.GetString())
                .ShouldBe(Candidate.Components);

            // Two pages, and both planes on disk for each — the 24-bit sRGB PNG and the 8-bit
            // grayscale one FS-13 §3 step 2 names.
            manifest.RootElement.GetProperty("pages").GetArrayLength().ShouldBe(2);
            foreach (int page in new[] { 1, 2 })
            {
                File.Exists(Path.Combine(entry, RasterCache.RgbFileName(page))).ShouldBeTrue();
                File.Exists(Path.Combine(entry, RasterCache.GrayFileName(page))).ShouldBeTrue();
            }
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Bypass rasterises on a key that is present, and the run state says so.
    /// </summary>
    /// <remarks>
    /// The whole of this cache's cache-bypass behaviour, and it is deliberately not probabilistic:
    /// the reproducibility rail asks that any bypass or sampling be seeded and the seed recorded,
    /// and a boolean a caller sets has nothing to seed. The harness has no random source at all by
    /// design, so a sampled bypass could not have been built here in the first place.
    /// </remarks>
    [Fact]
    public void Bypass_rasterises_on_a_present_key_and_records_that_it_did()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            byte[] pdf = Committed(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName);
            new RasterCache(temp.FullName).GetOrAdd(Candidate, () => PdfRaster.Rasterise(pdf, "oracle.pdf"));

            var bypassing = new RasterCache(temp.FullName, bypass: true);
            bypassing.Bypass.ShouldBeTrue();

            int rasterisations = 0;
            (RasterResult _, RasterCacheOutcome outcome) = bypassing.GetOrAdd(Candidate, () =>
            {
                rasterisations++;
                return PdfRaster.Rasterise(pdf, "oracle.pdf");
            });

            rasterisations.ShouldBe(1);
            outcome.Disposition.ShouldBe(RasterCacheDisposition.Bypassed);
            outcome.Key.ShouldBe(RasterCache.Digest(Candidate));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A rasterisation that failed is never stored.
    /// </summary>
    /// <remarks>
    /// HRN004 stops the file (FS-13 §3 step 2), and a cached failure would make the next run's
    /// diagnosis a property of the cache rather than of the document — the file would keep failing
    /// after the document that failed had been replaced.
    /// </remarks>
    [Fact]
    public void A_failed_rasterisation_is_not_stored()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);

            (RasterResult result, RasterCacheOutcome outcome) = cache.GetOrAdd(
                Candidate,
                () => PdfRaster.Rasterise("not a PDF"u8.ToArray(), "runs/candidate.pdf"));

            result.Ok.ShouldBeFalse();
            result.Diagnostic.ShouldNotBeNull().Code.Id.ShouldBe("HRN004");
            outcome.Disposition.ShouldBe(RasterCacheDisposition.Miss);

            cache.Contains(Candidate).ShouldBeFalse();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A half-written entry is a miss, not a failure.
    /// </summary>
    /// <remarks>
    /// The cache is a CI artefact tree a cancelled job can leave mid-write, and the manifest is
    /// written last so an interrupted entry names no page whose planes are missing. This row deletes
    /// a plane the manifest does name, which is the other half of the same case.
    /// </remarks>
    [Fact]
    public void An_entry_missing_a_plane_is_a_miss()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            byte[] pdf = Committed(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName);
            cache.GetOrAdd(Candidate, () => PdfRaster.Rasterise(pdf, "oracle.pdf"));

            string digest = RasterCache.Digest(Candidate);
            File.Delete(Path.Combine(temp.FullName, digest[..2], digest, RasterCache.GrayFileName(1)));

            cache.Contains(Candidate).ShouldBeFalse();

            int rasterisations = 0;
            (RasterResult _, RasterCacheOutcome outcome) = cache.GetOrAdd(Candidate, () =>
            {
                rasterisations++;
                return PdfRaster.Rasterise(pdf, "oracle.pdf");
            });

            rasterisations.ShouldBe(1);
            outcome.Disposition.ShouldBe(RasterCacheDisposition.Miss);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A page's media box survives the cache bit for bit.
    /// </summary>
    /// <remarks>
    /// The manifest used to write <c>widthPt</c>/<c>heightPt</c> with <c>"0.####"</c>, so a page
    /// that hit the cache and the identical page that missed it disagreed in the sixth decimal —
    /// and <see cref="MediaBoxDelta.IsZero"/>, which is the first question the step-5 drift rule
    /// asks, came back false for one document compared with itself. The committed pairs' 612 × 792
    /// box round-trips through four decimals unharmed, which is exactly why this row supplies A4's
    /// real value instead: 595.2760009765625 pt is what a PDF produced at 210 mm actually carries.
    /// </remarks>
    [Fact]
    public void A_media_box_survives_the_cache_bit_for_bit()
    {
        const double widthPt = 595.2760009765625;
        const double heightPt = 841.8900146484375;

        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            RasterResult synthetic = new(
                new RasterDocument([Synthetic(4, 3, widthPt, heightPt)]),
                null);

            cache.GetOrAdd(Candidate, () => synthetic);
            (RasterResult hit, RasterCacheOutcome outcome) = cache.GetOrAdd(
                Candidate,
                () => throw new InvalidOperationException("a hit must not rasterise"));

            outcome.Disposition.ShouldBe(RasterCacheDisposition.Hit);
            RasterPage page = hit.Document.ShouldNotBeNull().Pages[0];

            // Bit for bit, not to a tolerance: a tolerance is what let the defect through.
            page.WidthPt.ShouldBe(widthPt);
            page.HeightPt.ShouldBe(heightPt);

            new MediaBoxDelta(
                1,
                page.WidthPt - widthPt,
                page.HeightPt - heightPt).IsZero.ShouldBeTrue();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A fractional media box survives the manifest on a machine whose culture writes a decimal
    /// comma.
    /// </summary>
    /// <remarks>
    /// <para>The media box is the only <see cref="double"/> the cache writes, and it goes into a
    /// JSON <em>number</em> literal — where a comma decimal separator is not a differently-spelled
    /// number but a syntax error. So a manifest formatted under the ambient culture would not read
    /// back wrong; it would not read back at all, and <c>TryRead</c> treats an unparseable manifest
    /// as a miss because that is the right answer to the half-written entry a cancelled job leaves.
    /// The two are indistinguishable from outside: on such a machine the cache would simply never
    /// hit, every run would pay for a full rasterisation, and nothing anywhere would say why.</para>
    /// <para><strong>The fractional box is what lets this row fail.</strong> A whole-numbered double
    /// formats with no decimal separator in any culture, so the committed pairs' 612 × 792 pt would
    /// round-trip through a hostile one and assert nothing — which is why A4's real
    /// 595.2760009765625 pt is the value here, as it is in
    /// <see cref="A_media_box_survives_the_cache_bit_for_bit"/> against the neighbouring defect.
    /// </para>
    /// <para>The manifest is parsed before the second lookup deliberately: a comma in the literal
    /// fails there, with a <c>JsonException</c> naming the file, rather than two assertions later as
    /// a miss that says nothing about its own cause.</para>
    /// </remarks>
    [Fact]
    public void A_fractional_media_box_survives_the_manifest_under_a_comma_decimal_culture()
    {
        const double widthPt = 595.2760009765625;
        const double heightPt = 841.8900146484375;

        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            HostileNumberCulture.Run(() =>
            {
                var cache = new RasterCache(temp.FullName);
                cache.GetOrAdd(
                    Candidate,
                    () => new RasterResult(new RasterDocument([Synthetic(4, 3, widthPt, heightPt)]), null));

                string digest = RasterCache.Digest(Candidate);
                using var manifest = JsonDocument.Parse(File.ReadAllText(
                    Path.Combine(temp.FullName, digest[..2], digest, RasterCache.ManifestFileName)));

                JsonElement written = manifest.RootElement.GetProperty("pages")[0];
                written.GetProperty("widthPt").GetDouble().ShouldBe(widthPt);
                written.GetProperty("heightPt").GetDouble().ShouldBe(heightPt);

                (RasterResult hit, RasterCacheOutcome outcome) = cache.GetOrAdd(
                    Candidate,
                    () => throw new InvalidOperationException("a hit must not rasterise"));

                outcome.Disposition.ShouldBe(RasterCacheDisposition.Hit);
                RasterPage stored = hit.Document.ShouldNotBeNull().Pages[0];
                stored.WidthPt.ShouldBe(widthPt);
                stored.HeightPt.ShouldBe(heightPt);

                return stored;
            });
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A plane overwritten with different pixels at the same extent is a miss, not a raster.
    /// </summary>
    /// <remarks>
    /// The extent alone does not identify a raster, so the manifest records a digest per plane. This
    /// row writes a *decodable* replacement of the right size — the case a length check and a
    /// successful decode both wave through, and the one that would otherwise be served up and
    /// produce a wrong SSIM with no diagnostic. A truncated or corrupt plane is caught either way,
    /// which is why the substitution here is a valid PNG.
    /// </remarks>
    [Fact]
    public void A_plane_replaced_by_a_decodable_impostor_of_the_same_size_is_a_miss()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            byte[] pdf = Committed(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName);
            cache.GetOrAdd(Candidate, () => PdfRaster.Rasterise(pdf, "oracle.pdf"));
            cache.Contains(Candidate).ShouldBeTrue();

            string digest = RasterCache.Digest(Candidate);
            string plane = Path.Combine(temp.FullName, digest[..2], digest, RasterCache.RgbFileName(1));

            // Same extent, all-black instead of the page. It decodes, and it is not the page.
            RasterPage page = PdfRasterTests.Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);
            byte[] impostor = PdfRaster.EncodePng(
                page.WidthPx,
                page.HeightPx,
                new byte[page.WidthPx * page.HeightPx * RasterConstants.RgbBytesPerPixel],
                SkiaSharp.SKColorType.Rgb888x);
            SkiaSharp.SKBitmap.Decode(impostor).ShouldNotBeNull("the impostor has to be a valid PNG");
            File.WriteAllBytes(plane, impostor);

            cache.Contains(Candidate).ShouldBeFalse();

            int rasterisations = 0;
            (RasterResult _, RasterCacheOutcome outcome) = cache.GetOrAdd(Candidate, () =>
            {
                rasterisations++;
                return PdfRaster.Rasterise(pdf, "oracle.pdf");
            });

            rasterisations.ShouldBe(1);
            outcome.Disposition.ShouldBe(RasterCacheDisposition.Miss);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>A cancelled token stops the cache before it reads or writes anything.</summary>
    /// <remarks>
    /// Encoding two PNGs per page is the second-largest cost in step 2 after the rasterisation, so
    /// the write loop reads the token too. A write cancelled part-way leaves planes with no
    /// manifest, which is the state <c>TryRead</c> already treats as a miss — and the reason the
    /// manifest goes last.
    /// </remarks>
    [Fact]
    public void A_cancelled_token_stops_the_cache_before_it_stores_anything()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cache-");
        try
        {
            var cache = new RasterCache(temp.FullName);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            int rasterisations = 0;
            Should.Throw<OperationCanceledException>(() => cache.GetOrAdd(
                Candidate,
                () =>
                {
                    rasterisations++;
                    return new RasterResult(new RasterDocument([Synthetic(2, 2, 1.0, 1.0)]), null);
                },
                cancelled.Token));

            rasterisations.ShouldBe(0, "the token is read before the work, not after it");
            cache.Contains(Candidate).ShouldBeFalse();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_cache_refuses_null_arguments()
    {
        Should.Throw<ArgumentNullException>(() => new RasterCache(null!));
        Should.Throw<ArgumentNullException>(() => RasterCache.Digest(null!));
        Should.Throw<ArgumentNullException>(() => RasterCache.Canonical(null!));
        Should.Throw<ArgumentNullException>(() => RasterCache.Sha256(null!));
        Should.Throw<ArgumentNullException>(() => RasterCache.RootFor(null!));
        Should.Throw<ArgumentNullException>(() => new RasterCache(".").GetOrAdd(null!, () => new RasterResult(null, null)));
        Should.Throw<ArgumentNullException>(() => new RasterCache(".").GetOrAdd(Candidate, null!));
    }

    [Fact]
    public void Sha256_is_lower_case_hex_of_the_bytes()
    {
        // The empty input's SHA-256 is a value anyone can check against any other implementation,
        // which is the point of pinning it rather than a digest of something from this tree.
        RasterCache.Sha256([]).ShouldBe("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
    }

    private static byte[] Committed(string fixtureId, string fileName) =>
        File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, fileName));

    /// <summary>A blank page of a stated pixel extent and media box.</summary>
    /// <param name="widthPx">Pixel width.</param>
    /// <param name="heightPx">Pixel height.</param>
    /// <param name="widthPt">Media-box width.</param>
    /// <param name="heightPt">Media-box height.</param>
    /// <returns>The page.</returns>
    /// <remarks>
    /// Synthetic rather than a committed pair's own page, because the two rows that use it are about
    /// what the manifest carries — a media box no fixture has, and a plane small enough that the
    /// row is about the round trip rather than about six megabytes of PNG.
    /// </remarks>
    private static RasterPage Synthetic(int widthPx, int heightPx, double widthPt, double heightPt) =>
        new(
            widthPx,
            heightPx,
            widthPt,
            heightPt,
            new byte[widthPx * heightPx * RasterConstants.RgbBytesPerPixel],
            new byte[widthPx * heightPx]);
}
