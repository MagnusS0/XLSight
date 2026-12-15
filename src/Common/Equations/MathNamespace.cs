namespace Sight.Common.Equations;

/// <summary>
/// The namespace of an element that <see cref="OmmlLatexWriter"/> reads. The caller maps its own namespace
/// classes to these values.
/// </summary>
internal enum MathNamespace : byte
{
    /// <summary>A namespace that the writer does not read, or no namespace.</summary>
    Other,

    /// <summary>Office math (<c>m:</c>).</summary>
    Math,

    /// <summary>
    /// The namespace of the properties of the host run that contains a math run. A <c>rPr</c> element of this
    /// namespace inside a math run holds the properties of that run.
    /// </summary>
    HostProperties,
}
