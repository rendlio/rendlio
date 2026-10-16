using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// <see cref="LoggingMetrics"/>: the recorder that stands in for the FS-16 §9 pipeline until B2-14
/// wires one.
/// </summary>
/// <remarks>
/// Every other class in this suite asserts metrics through <see cref="RecordingMetrics"/>, which is
/// the port and not the shipped implementation — so the thing an operator will actually go looking
/// for, <c>rendlio_play_emails_sent_total</c> in a log line, is asserted here and nowhere else.
/// </remarks>
public sealed class MetricsTests
{
    [Fact]
    public void A_counter_reaches_the_log_with_its_name_value_and_dimensions()
    {
        // The whole reason this class exists rather than a no-op recorder: a counter nobody can find
        // afterwards is indistinguishable from one that was never incremented.
        using var recorded = Recorded.At(LogLevel.Debug);

        recorded.Metrics.Count(
            EmailMetrics.SentTotal,
            1,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [EmailMetrics.TemplateDimension] = "playground-report",
            });

        string line = recorded.Lines.ShouldHaveSingleItem();
        line.ShouldContain(EmailMetrics.SentTotal);
        line.ShouldContain("+= 1");
        line.ShouldContain("template=playground-report");
    }

    [Fact]
    public void Dimensions_are_written_in_ordinal_key_order_so_the_line_is_searchable()
    {
        // Two dimensions given in the wrong order must still produce one spelling of the line: a
        // grep for a fixed string is the only query this recorder supports.
        using var recorded = Recorded.At(LogLevel.Debug);

        recorded.Metrics.Count(
            EmailMetrics.DroppedTotal,
            1,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [EmailMetrics.TransientDimension] = "false",
                [EmailMetrics.ReasonDimension] = "duplicate",
            });

        recorded.Lines.ShouldHaveSingleItem().ShouldContain("[reason=duplicate transient=false]");
    }

    [Fact]
    public void A_counter_with_no_dimensions_still_renders_a_line()
    {
        using var recorded = Recorded.At(LogLevel.Debug);

        recorded.Metrics.Count(EmailMetrics.FailedTotal);

        recorded.Lines.ShouldHaveSingleItem().ShouldContain("[-]");
    }

    [Fact]
    public void Nothing_is_formatted_when_debug_is_off()
    {
        // The deliberate early return: formatting the dimensions allocates, so the level is asked
        // first. Pinned because the consequence of getting it backwards is invisible — the counters
        // would still be "recorded", just nowhere anyone could read them.
        using var recorded = Recorded.At(LogLevel.Information);

        recorded.Metrics.Count(EmailMetrics.SentTotal, 1);

        recorded.Lines.ShouldBeEmpty();
    }

    [Fact]
    public void The_recorder_refuses_a_null_metric_name_and_a_null_logger()
    {
        using var recorded = Recorded.At(LogLevel.Debug);

        Should.Throw<ArgumentNullException>(() => recorded.Metrics.Count(null!));
        Should.Throw<ArgumentNullException>(() => new LoggingMetrics(null!));
    }

    [Fact]
    public void The_FS16_metric_name_is_the_one_section_nine_quotes()
    {
        // Quoted, not paraphrased: rendlio_play_emails_sent_total{template}. The other two names are
        // this lane's own (E-OPEN-4), and they stay in the same family so one query finds all three.
        EmailMetrics.SentTotal.ShouldBe("rendlio_play_emails_sent_total");
        EmailMetrics.TemplateDimension.ShouldBe("template");

        foreach (string name in new[]
        {
            EmailMetrics.SentTotal,
            EmailMetrics.DroppedTotal,
            EmailMetrics.FailedTotal,
        })
        {
            name.ShouldStartWith("rendlio_play_emails_");
            name.ShouldEndWith("_total");
        }
    }

    /// <summary>One <see cref="LoggingMetrics"/> over a recorder, at a chosen minimum level.</summary>
    private sealed class Recorded : IDisposable
    {
        private readonly ILoggerFactory _factory;
        private readonly RecordingLoggerProvider _logs;

        private Recorded(ILoggerFactory factory, RecordingLoggerProvider logs, LoggingMetrics metrics)
        {
            _factory = factory;
            _logs = logs;
            Metrics = metrics;
        }

        internal LoggingMetrics Metrics { get; }

        internal IReadOnlyList<string> Lines => _logs.Lines;

        internal static Recorded At(LogLevel minimum)
        {
            RecordingLoggerProvider logs = new();
            ILoggerFactory factory = LoggerFactory.Create(builder =>
            {
                builder.SetMinimumLevel(minimum);
                builder.AddProvider(logs);
            });

            return new Recorded(factory, logs, new LoggingMetrics(factory.CreateLogger<LoggingMetrics>()));
        }

        public void Dispose() => _factory.Dispose();
    }
}
