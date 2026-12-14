using System.Buffers;

namespace DocSight.Tests.TestSupport;

/// <summary>
/// One-call conversions for tests of the Markdown: each opens a <see cref="DocxDocument"/> with the limits of the options, converts it once
/// and disposes it, so a test of a rule reads as one call.
/// </summary>
internal static class DocxConvert
{
    public static DocxMarkdownResult Convert(Stream input, IBufferWriter<byte> output, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(input, options?.Limits);
        return document.ConvertToMarkdown(output, options);
    }

    public static DocxMarkdownResult Convert(string path, IBufferWriter<byte> output, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(path, options?.Limits);
        return document.ConvertToMarkdown(output, options);
    }

    public static DocxMarkdownResult Convert(Stream input, Stream output, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(input, options?.Limits);
        return document.ConvertToMarkdown(output, options);
    }

    public static DocxMarkdownResult Convert(string path, Stream output, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(path, options?.Limits);
        return document.ConvertToMarkdown(output, options);
    }

    public static string ConvertToString(Stream input, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(input, options?.Limits);
        return document.ConvertToString(options);
    }

    public static string ConvertToString(string path, DocxMarkdownOptions? options = null)
    {
        using DocxDocument document = DocxDocument.Open(path, options?.Limits);
        return document.ConvertToString(options);
    }

    public static async Task<DocxMarkdownResult> ConvertAsync(Stream input, Stream output, DocxMarkdownOptions? options = null, CancellationToken cancellationToken = default)
    {
        DocxDocument document = await DocxDocument.OpenAsync(input, options?.Limits, cancellationToken);
        await using (document)
        {
            return await document.ConvertToMarkdownAsync(output, options, cancellationToken);
        }
    }

    public static async Task<DocxMarkdownResult> ConvertAsync(string path, Stream output, DocxMarkdownOptions? options = null, CancellationToken cancellationToken = default)
    {
        DocxDocument document = await DocxDocument.OpenAsync(path, options?.Limits, cancellationToken);
        await using (document)
        {
            return await document.ConvertToMarkdownAsync(output, options, cancellationToken);
        }
    }
}
