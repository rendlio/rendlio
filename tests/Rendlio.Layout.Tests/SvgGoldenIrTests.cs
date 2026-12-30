using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Three hand-authored icons, pinned as canonical IR JSON (FS-08 §6) — the byte-for-byte record
/// that FS-00 §3 R4's determinism claim rests on for this front.
/// </summary>
/// <remarks>
/// <para><b>Why the canonical serializer and not a list of assertions.</b> Every other suite here
/// asserts a property: that an arc lies on its ellipse, that a cascade resolves the right colour.
/// A property assertion cannot see a change that is correct on every property it names and still
/// moves the emitted bytes — an extra segment in a split, a coordinate that rounds the other way at
/// the quantum, an op emitted in a different order. FS-08 §6.1 rule 6 makes the canonical form an
/// algorithm rather than an intent precisely so this comparison is possible, and these three
/// goldens are where the translator is held to it.</para>
/// <para><b>Regenerating one is a review decision.</b> A golden that changes is either a defect or
/// a deliberate improvement to the emitted geometry; there is no third case, and the diff is
/// readable enough to tell which.</para>
/// </remarks>
public sealed class SvgGoldenIrTests
{
    /// <summary>
    /// A chevron: cubics, a relative command, a theme hook resolved against the workbook theme, and
    /// a group transform flattened into the coordinates.
    /// </summary>
    private const string Chevron = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">
          <style>.MsftOfcThm_Accent1_Fill_v2{fill:#B4B4B4}</style>
          <g transform="translate(2,2) scale(0.875)">
            <path class="MsftOfcThm_Accent1_Fill_v2"
                  d="M8 4C8 4 20 14 20 16S8 28 8 28l4 4 16-16L12 0Z"/>
          </g>
        </svg>
        """;

    /// <summary>
    /// A badge: a rounded rect whose corners are the arc rule's, a circle, an <c>evenodd</c> fill
    /// and a folded <c>fill-opacity</c>.
    /// </summary>
    private const string Badge = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 32">
          <rect x="1" y="1" width="46" height="30" rx="6" ry="4"
                fill="#1F4E79" fill-opacity="0.8" fill-rule="evenodd"/>
          <circle cx="12" cy="16" r="5" fill="currentColor" color="#FFC000"/>
          <path d="M22 10h18v12H22z" fill="rgb(100%, 100%, 100%)" fill-opacity="0.25"/>
        </svg>
        """;

    /// <summary>
    /// A repeat: a <c>symbol</c> with its own viewBox, instantiated twice through <c>use</c>, with
    /// a dashed stroke whose offset lands on an even entry boundary and is carried by rotation.
    /// </summary>
    private const string Repeat = """
        <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 64 32">
          <defs>
            <symbol id="tick" viewBox="0 0 16 16">
              <path d="M2 8l4 4 8-8" fill="none" stroke="#2E7D32" stroke-width="2"
                    stroke-linecap="round" stroke-linejoin="round" stroke-miterlimit="10"
                    stroke-dasharray="1 2 3 4" stroke-dashoffset="3"/>
            </symbol>
          </defs>
          <use xlink:href="#tick" x="0" y="0" width="32" height="32"/>
          <use xlink:href="#tick" x="32" y="0" width="32" height="32"/>
        </svg>
        """;

    /// <summary>The golden for <see cref="Chevron"/>.</summary>
    private const string ChevronGolden = """
        "ops": [
          {
            "op": "save"
          },
          {
            "op": "clipRect",
            "rect": {
              "x": 0,
              "y": 0,
              "w": 96,
              "h": 96
            }
          },
          {
            "op": "fillPath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  27,
                  16.5
                ]
              },
              {
                "cmd": "C",
                "args": [
                  27,
                  16.5,
                  58.5,
                  42.75,
                  58.5,
                  48
                ]
              },
              {
                "cmd": "C",
                "args": [
                  58.5,
                  53.25,
                  27,
                  79.5,
                  27,
                  79.5
                ]
              },
              {
                "cmd": "L",
                "args": [
                  37.5,
                  90
                ]
              },
              {
                "cmd": "L",
                "args": [
                  79.5,
                  48
                ]
              },
              {
                "cmd": "L",
                "args": [
                  37.5,
                  6
                ]
              },
              {
                "cmd": "Z",
                "args": []
              }
            ],
            "rgba": "#1309a8ff",
            "fillRule": "nonzero"
          },
          {
            "op": "restore"
          }
        ]
        """;

    /// <summary>The golden for <see cref="Badge"/>.</summary>
    private const string BadgeGolden = """
        "ops": [
          {
            "op": "save"
          },
          {
            "op": "clipRect",
            "rect": {
              "x": 0,
              "y": 16,
              "w": 96,
              "h": 64
            }
          },
          {
            "op": "fillPath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  14,
                  18
                ]
              },
              {
                "cmd": "L",
                "args": [
                  82,
                  18
                ]
              },
              {
                "cmd": "C",
                "args": [
                  85.1826,
                  18,
                  88.2348,
                  18.8429,
                  90.4853,
                  20.3431
                ]
              },
              {
                "cmd": "C",
                "args": [
                  92.7357,
                  21.8434,
                  94,
                  23.8783,
                  94,
                  26
                ]
              },
              {
                "cmd": "L",
                "args": [
                  94,
                  70
                ]
              },
              {
                "cmd": "C",
                "args": [
                  94,
                  72.1217,
                  92.7357,
                  74.1566,
                  90.4853,
                  75.6569
                ]
              },
              {
                "cmd": "C",
                "args": [
                  88.2348,
                  77.1571,
                  85.1826,
                  78,
                  82,
                  78
                ]
              },
              {
                "cmd": "L",
                "args": [
                  14,
                  78
                ]
              },
              {
                "cmd": "C",
                "args": [
                  10.8174,
                  78,
                  7.7652,
                  77.1571,
                  5.5147,
                  75.6569
                ]
              },
              {
                "cmd": "C",
                "args": [
                  3.2643,
                  74.1566,
                  2,
                  72.1217,
                  2,
                  70
                ]
              },
              {
                "cmd": "L",
                "args": [
                  2,
                  26
                ]
              },
              {
                "cmd": "C",
                "args": [
                  2,
                  23.8783,
                  3.2643,
                  21.8434,
                  5.5147,
                  20.3431
                ]
              },
              {
                "cmd": "C",
                "args": [
                  7.7652,
                  18.8429,
                  10.8174,
                  18,
                  14,
                  18
                ]
              },
              {
                "cmd": "Z",
                "args": []
              }
            ],
            "rgba": "#1f4e79cc",
            "fillRule": "evenodd"
          },
          {
            "op": "fillPath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  34,
                  48
                ]
              },
              {
                "cmd": "C",
                "args": [
                  34,
                  51.0432,
                  32.6142,
                  53.9209,
                  30.2349,
                  55.8183
                ]
              },
              {
                "cmd": "C",
                "args": [
                  27.8556,
                  57.7157,
                  24.7417,
                  58.4265,
                  21.7748,
                  57.7493
                ]
              },
              {
                "cmd": "C",
                "args": [
                  18.8078,
                  57.0721,
                  16.3107,
                  55.0807,
                  14.9903,
                  52.3388
                ]
              },
              {
                "cmd": "C",
                "args": [
                  13.6699,
                  49.597,
                  13.6699,
                  46.403,
                  14.9903,
                  43.6612
                ]
              },
              {
                "cmd": "C",
                "args": [
                  16.3107,
                  40.9193,
                  18.8078,
                  38.9279,
                  21.7748,
                  38.2507
                ]
              },
              {
                "cmd": "C",
                "args": [
                  24.7417,
                  37.5735,
                  27.8556,
                  38.2843,
                  30.2349,
                  40.1817
                ]
              },
              {
                "cmd": "C",
                "args": [
                  32.6142,
                  42.0791,
                  34,
                  44.9568,
                  34,
                  48
                ]
              },
              {
                "cmd": "Z",
                "args": []
              }
            ],
            "rgba": "#ffc000ff",
            "fillRule": "nonzero"
          },
          {
            "op": "fillPath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  44,
                  36
                ]
              },
              {
                "cmd": "L",
                "args": [
                  80,
                  36
                ]
              },
              {
                "cmd": "L",
                "args": [
                  80,
                  60
                ]
              },
              {
                "cmd": "L",
                "args": [
                  44,
                  60
                ]
              },
              {
                "cmd": "Z",
                "args": []
              }
            ],
            "rgba": "#ffffff40",
            "fillRule": "nonzero"
          },
          {
            "op": "restore"
          }
        ]
        """;

    /// <summary>The golden for <see cref="Repeat"/>.</summary>
    private const string RepeatGolden = """
        "ops": [
          {
            "op": "save"
          },
          {
            "op": "clipRect",
            "rect": {
              "x": 0,
              "y": 24,
              "w": 96,
              "h": 48
            }
          },
          {
            "op": "save"
          },
          {
            "op": "clipRect",
            "rect": {
              "x": 0,
              "y": 24,
              "w": 48,
              "h": 48
            }
          },
          {
            "op": "strokePath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  6,
                  48
                ]
              },
              {
                "cmd": "L",
                "args": [
                  18,
                  60
                ]
              },
              {
                "cmd": "L",
                "args": [
                  42,
                  36
                ]
              }
            ],
            "rgba": "#2e7d32ff",
            "widthPt": 6,
            "dash": [
              9,
              12,
              3,
              6
            ],
            "cap": "round",
            "join": "round"
          },
          {
            "op": "restore"
          },
          {
            "op": "save"
          },
          {
            "op": "clipRect",
            "rect": {
              "x": 48,
              "y": 24,
              "w": 48,
              "h": 48
            }
          },
          {
            "op": "strokePath",
            "path": [
              {
                "cmd": "M",
                "args": [
                  54,
                  48
                ]
              },
              {
                "cmd": "L",
                "args": [
                  66,
                  60
                ]
              },
              {
                "cmd": "L",
                "args": [
                  90,
                  36
                ]
              }
            ],
            "rgba": "#2e7d32ff",
            "widthPt": 6,
            "dash": [
              9,
              12,
              3,
              6
            ],
            "cap": "round",
            "join": "round"
          },
          {
            "op": "restore"
          },
          {
            "op": "restore"
          }
        ]
        """;

    /// <summary>Each icon's canonical IR is byte-for-byte what it was when it was pinned.</summary>
    [Theory]
    [InlineData(nameof(Chevron))]
    [InlineData(nameof(Badge))]
    [InlineData(nameof(Repeat))]
    public void Each_icons_canonical_ir_is_byte_for_byte_what_it_was_pinned_as(string name)
    {
        (string source, string golden) = name switch
        {
            nameof(Chevron) => (Chevron, ChevronGolden),
            nameof(Badge) => (Badge, BadgeGolden),
            _ => (Repeat, RepeatGolden),
        };

        Canonical(source).ShouldBe(
            golden,
            $"The canonical IR of the '{name}' icon moved. That is either a defect or a deliberate "
                + "improvement to the emitted geometry; read the diff and decide which before "
                + "repinning.");
    }

    /// <summary>
    /// The same source translated twice is the same bytes — the determinism claim stated as a
    /// property rather than only as a pin, so a golden that was regenerated wrongly still has
    /// something holding it.
    /// </summary>
    [Theory]
    [InlineData(nameof(Chevron))]
    [InlineData(nameof(Badge))]
    [InlineData(nameof(Repeat))]
    public void Translating_the_same_part_twice_gives_the_same_bytes(string name)
    {
        string source = name switch
        {
            nameof(Chevron) => Chevron,
            nameof(Badge) => Badge,
            _ => Repeat,
        };

        Canonical(source).ShouldBe(Canonical(source));
    }

    /// <summary>Each icon is drawn as vector, so the goldens are of a picture and not of a fallback.</summary>
    [Fact]
    public void Every_golden_icon_is_carried_as_vector()
    {
        foreach (string source in (string[])[Chevron, Badge, Repeat])
        {
            SvgTranslation translation = SvgHarness.Translate(source, theme: SvgHarness.Theme());

            translation.Outcome.ShouldNotBe(
                SvgOutcome.Unsupported,
                "A golden of an empty op list would pin nothing about the translator.");
            translation.Ops.OfType<IrFillPathOp>().Concat<IrOp>(translation.Ops.OfType<IrStrokePathOp>())
                .ShouldNotBeEmpty();
        }
    }

    /// <summary>
    /// The translated ops as one page of canonical IR. The document wrapper is the smallest one
    /// FS-08 §3 admits: what is being pinned is the op list, and everything around it is constant.
    /// </summary>
    /// <remarks>
    /// The frame is 96 pt wide, in the icon's own aspect and centred on a 96 pt square page, so the
    /// picture fills it at one scale (FS-01 §2.1.1's viewport rule).
    /// </remarks>
    private static string Canonical(string source)
    {
        double height = source switch
        {
            Badge => 64,
            Repeat => 48,
            _ => 96,
        };

        SvgTranslation translation = SvgHarness.Translate(
            source,
            frame: new IrRect(0, (96 - height) / 2, 96, height),
            theme: SvgHarness.Theme());

        var document = new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(96, 96, translation.Ops)]);

        // The `ops` array alone: the document wrapper around it is constant, and pinning it a
        // third time would only make each golden longer to read.
        string json = IrJson.Write(document);
        int start = json.IndexOf("\"ops\": [", StringComparison.Ordinal);
        int depth = 0;
        int end = json.IndexOf('[', start);

        while (true)
        {
            if (json[end] == '[')
            {
                depth++;
            }
            else if (json[end] == ']' && --depth == 0)
            {
                break;
            }

            end++;
        }

        // Dedented by the six spaces of the document-level indent, so the fragment reads as a thing
        // in its own right rather than as a slice of a page.
        IEnumerable<string> lines = json[start..(end + 1)]
            .Split(Newline)
            .Select(line => line.StartsWith(DocumentIndent, StringComparison.Ordinal)
                ? line[DocumentIndent.Length..]
                : line);

        return string.Join(Newline, lines);
    }

    /// <summary>The line separator FS-08 §6's canonical form writes, whatever the host's is.</summary>
    private const char Newline = (char)0x0A;

    /// <summary>The indent a page's <c>ops</c> array sits at inside a whole document.</summary>
    private const string DocumentIndent = "      ";
}
