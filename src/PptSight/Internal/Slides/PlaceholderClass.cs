namespace PptSight.Internal.Slides;

/// <summary>
/// The class of a placeholder type: the types of one class share the master placeholder that they match and the text style of the master
/// that they use. The title class uses <c>titleStyle</c>, the body class <c>bodyStyle</c>, and the other class <c>otherStyle</c>.
/// </summary>
internal enum PlaceholderClass : byte
{
    /// <summary><c>title</c> and <c>ctrTitle</c>.</summary>
    Title,

    /// <summary>Every type that holds content: <c>body</c>, <c>subTitle</c>, <c>obj</c> and the object types.</summary>
    Body,

    /// <summary>Date, slide number, footer and header.</summary>
    Other,
}
