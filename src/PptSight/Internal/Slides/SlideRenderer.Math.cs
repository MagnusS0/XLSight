using Sight.Common.Text;

namespace PptSight.Internal.Slides;

// The equations of a paragraph (PS-MTH-01 to PS-MTH-05). An a14:m in a:p holds one or more m:oMath. The element is read where it stands, equation by equation, and each
// equation goes to the sink as LaTeX. The sink decides between an inline equation and a display block, because that depends on the rest of the paragraph.
internal sealed partial class SlideRenderer<TSink>
{
    // The reader of equations, for the slide and for the diagrams of the slide. It is created at the first equation.
    private EquationReader? _equations;

    private void ReadEquation(ref TSink sink)
    {
        if (!_paragraphStarted)
        {
            StartParagraph(ref sink);
        }

        CloseLink(ref sink);
        EquationReader equations = _equations ??= new EquationReader();
        equations.Begin(_reader);
        while (!sink.Stopped)
        {
            EquationPiece piece = equations.Next(out ReadOnlySpan<byte> bytes);
            if (piece == EquationPiece.End)
            {
                return;
            }

            if (piece == EquationPiece.Equation)
            {
                _paragraphHasText = true;
                sink.Equation(bytes);
            }
            else
            {
                // The plain text of an equation that passed a limit is text of the paragraph (PS-MTH-04).
                _cleaner.Reset();
                ReadOnlySpan<byte> text = _cleaner.Clean(bytes, isCData: true);
                _paragraphHasText |= Utf8WhiteSpace.HasNonWhiteSpace(text);
                sink.Text(text, RunFlags.None);
            }
        }
    }
}
