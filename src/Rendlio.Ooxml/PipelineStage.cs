namespace Rendlio.Ooxml;

/// <summary>
/// The pipeline stage a <see cref="ResourceGovernor.Checkpoint(PipelineStage)"/> call belongs
/// to (FS-12 §6). The value names the stage in the message of a limit that trips there; it
/// never changes what the checkpoint enforces.
/// </summary>
public enum PipelineStage
{
    /// <summary>Guarded container walk and XML reading (FS-00 §3 stage 1).</summary>
    Parse,

    /// <summary>Workbook model construction and style resolution (stage 2).</summary>
    Model,

    /// <summary>Recalculation (stage 3, FS-11).</summary>
    Recalc,

    /// <summary>Grid metrics, text measurement, pagination (stage 5).</summary>
    Layout,

    /// <summary>IR emission to PDF/PNG (stage 7).</summary>
    Render,

    /// <summary>Compat-report assembly (stage 8).</summary>
    Report,
}
