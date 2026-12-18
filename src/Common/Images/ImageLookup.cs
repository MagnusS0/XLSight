using System.Text;
using Sight.Common.Markdown;

namespace Sight.Common.Images;

/// <summary>The lookup from the text of a Markdown destination, or a part name, to the image that it names.</summary>
/// <remarks>
/// Each image has the key of its part name and the keys of its destination as <see cref="LinkDestination"/> writes it, with and without the
/// <c>&lt;...&gt;</c> that wraps a name with white space or parentheses. The keys come from the writer of the converters, so no text is unescaped
/// here. A key that two images share maps to nothing, which refuses it: a path must never give the bytes of a part that the caller did not
/// mean. The keys of an image whose part name two zip entries share are refused too.
/// </remarks>
/// <typeparam name="T">The image type of the product.</typeparam>
internal sealed class ImageLookup<T>
    where T : class
{
    private readonly Dictionary<string, T?> _lookup = new(StringComparer.Ordinal);

    /// <summary>Builds the lookup. <paramref name="sharedPartNames"/> are the part names that more than one zip entry gives (see <see cref="ImagePartNames.Shared"/>).</summary>
    public ImageLookup(IReadOnlyList<T> images, Func<T, string> partName, HashSet<string> sharedPartNames)
    {
        using var unit = new UnitBuffer();
        foreach (T image in images)
        {
            string name = partName(image);
            unit.Clear();
            LinkDestination.WriteExternal(Encoding.UTF8.GetBytes(name), unit);
            string destination = Encoding.UTF8.GetString(unit.Written);
            T? value = sharedPartNames.Contains(name) ? null : image;
            Add(name, value);
            Add(destination, value);
            if (destination is ['<', .., '>'] && !name.StartsWith('<'))
            {
                Add(destination[1..^1], value);
            }
        }
    }

    /// <summary>Finds the image whose part name, or whose destination text, is <paramref name="path"/>. The comparison is ordinal.</summary>
    /// <returns><see langword="true"/> when exactly one image has the key.</returns>
    public bool TryGet(string path, out T? image) => _lookup.TryGetValue(path, out image) && image is not null;

    private void Add(string key, T? image)
    {
        if (!_lookup.TryAdd(key, image) && (image is null || !ReferenceEquals(_lookup[key], image)))
        {
            _lookup[key] = null;
        }
    }
}
