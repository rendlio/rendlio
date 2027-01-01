using System.Reflection;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.4 as a contract: one seam, one implementation behind it, and one place the level lives.
/// </summary>
public class Fs07FlateContractTests
{
    [Fact]
    public void The_seam_is_one_method_taking_a_span_and_returning_the_finished_stream()
    {
        MethodInfo method = Assert.Single(typeof(IFlate).GetMethods());

        Assert.Equal(nameof(IFlate.Compress), method.Name);
        Assert.Equal(typeof(byte[]), method.ReturnType);

        ParameterInfo parameter = Assert.Single(method.GetParameters());
        Assert.Equal(typeof(ReadOnlySpan<byte>), parameter.ParameterType);

        // A span rather than an array: the emitter slices its own buffers, and a seam that forced a
        // copy per stream would be paid on every object in the document.
        Assert.Equal("data", parameter.Name);
    }

    [Fact]
    public void The_pinned_implementation_is_the_only_way_to_build_one()
    {
        Assert.Empty(typeof(PinnedFlate).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        Assert.True(typeof(PinnedFlate).IsSealed);
        Assert.IsAssignableFrom<IFlate>(PinnedFlate.Instance);
        Assert.Same(PinnedFlate.Instance, PinnedFlate.Instance);
    }

    [Fact]
    public void A_host_is_asked_after_every_megabyte_and_no_byte_depends_on_it()
    {
        // FS-12 §6: the content of one page can be hundreds of megabytes, and packing them takes minutes.
        byte[] data = new byte[(5 << 19) + 1];
        for (int at = 0; at < data.Length; at++)
        {
            data[at] = (byte)((at * 31 % 251) ^ (at >> 9));
        }

        int asked = 0;
        var asking = PinnedFlate.Asking(() => asked++);

        Assert.Equal(PinnedFlate.Instance.Compress(data), asking.Compress(data));
        Assert.Equal(2, asked);

        asking.Compress(data.AsSpan(0, 1 << 20));
        Assert.Equal(2, asked);

        asked = 0;
        var stopped = PinnedFlate.Asking(() =>
        {
            asked++;
            throw new OperationCanceledException();
        });

        Assert.Throws<OperationCanceledException>(() => stopped.Compress(data));
        Assert.Equal(1, asked);
        Assert.Throws<ArgumentNullException>(static () => PinnedFlate.Asking(null!));
    }

    [Fact]
    public void The_machinery_behind_the_seam_is_not_public()
    {
        // The seam is the public surface; RFC 1951 is an implementation. A consumer that bound to
        // the encoder directly would make the swap FS-07 §8.4 keeps open a breaking change.
        //
        // Four names, and deliberately so: this is §8.4's own claim, and Assert.NotNull is what
        // keeps it from going vacuous when one of them is renamed. It is not the assembly's
        // public-surface census — a denylist cannot be, since it says nothing about a type nobody
        // added to it. That census is
        // Fs07EmitterContractTests.The_assembly_publishes_the_seam_and_nothing_behind_it.
        foreach (string name in new[] { "DeflateEncoder", "HuffmanCode", "DeflateBitWriter", "FlateSettings" })
        {
            Type? type = typeof(PinnedDeflate).Assembly.GetType($"Rendlio.Ir.{name}");

            Assert.NotNull(type);
            Assert.False(type.IsPublic, $"{name} is public; only PinnedDeflate, IFlate and PinnedFlate are.");
        }
    }

    [Fact]
    public void The_level_and_its_four_parameters_are_stated_once()
    {
        // FS-07 §8.4 names level 6. The four numbers are what level 6 means as an effort setting,
        // and no call site spells any of them — a grep for the literals outside FlateSettings is
        // what the reviewer of a later tuning change reads.
        Assert.Equal(6, FlateSettings.Level);
        Assert.Equal(32, FlateSettings.GoodLength);
        Assert.Equal(16, FlateSettings.MaxLazy);
        Assert.Equal(128, FlateSettings.NiceLength);
        Assert.Equal(128, FlateSettings.MaxChain);
    }
}
