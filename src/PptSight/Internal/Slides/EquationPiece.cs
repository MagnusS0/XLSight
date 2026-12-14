namespace PptSight.Internal.Slides;

/// <summary>What <see cref="EquationReader.Next"/> found.</summary>
internal enum EquationPiece : byte
{
    /// <summary>The equation element ended.</summary>
    End,

    /// <summary>The LaTeX of one finished equation.</summary>
    Equation,

    /// <summary>Plain text of an equation that passed a limit (PS-MTH-04). The bytes are not cleaned.</summary>
    Text,
}
