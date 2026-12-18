namespace PptSight.Internal.Slides;

internal static class PlaceholderClasses
{
    public static PlaceholderClass Of(PlaceholderType type) => type switch
    {
        PlaceholderType.Title or PlaceholderType.CtrTitle => PlaceholderClass.Title,
        PlaceholderType.Date or PlaceholderType.SlideNumber or PlaceholderType.Footer or PlaceholderType.Header => PlaceholderClass.Other,
        _ => PlaceholderClass.Body,
    };
}
