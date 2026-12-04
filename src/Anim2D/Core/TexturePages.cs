using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    /// <summary>
    /// A set of packed texture pages and the named images inside them, read from a <c>.pages.json</c> file.
    /// The renderer loads the page images and fills <see cref="TexturePage.RendererHandle"/>.
    /// </summary>
    public sealed class TexturePages
    {
        public const int FormatVersion = 1;

        public readonly List<TexturePage> Pages = new();
        readonly Dictionary<string, TextureRegion> _regions = new(StringComparer.Ordinal);

        public IEnumerable<TextureRegion> Regions => _regions.Values;

        public TextureRegion? Find(string name) => _regions.TryGetValue(name, out var r) ? r : null;

        public void Add(TextureRegion region)
        {
            ArgumentNullException.ThrowIfNull(region);
            string key = region.Index >= 0 ? $"{region.Name}#{region.Index}" : region.Name;
            _regions[key] = region;
        }

        /// <summary>Finds frame <paramref name="index"/> of an image sequence.</summary>
        public TextureRegion? Find(string name, int index) => Find($"{name}#{index}");

        public static TexturePages Read(ReadOnlySpan<byte> utf8Json)
        {
            var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            int version = root.TryGetProperty("version", out var v) ? v.GetInt32() : 1;
            int minReader = root.TryGetProperty("minReader", out var mr) ? mr.GetInt32() : version;
            if (minReader > FormatVersion)
                throw new InvalidDataException($"texture pages need reader version {minReader}; this runtime reads version {FormatVersion}");

            var result = new TexturePages();
            foreach (var pe in root.GetProperty("pages").EnumerateArray())
            {
                var page = new TexturePage
                {
                    ImagePath = pe.GetProperty("image").GetString() ?? "",
                    Width = pe.GetProperty("width").GetInt32(),
                    Height = pe.GetProperty("height").GetInt32(),
                    Premultiplied = !pe.TryGetProperty("premultiplied", out var pm) || pm.GetBoolean(),
                    Linear = !pe.TryGetProperty("filter", out var f) || f.GetString() != "nearest",
                };
                result.Pages.Add(page);
                foreach (var re in pe.GetProperty("regions").EnumerateArray())
                {
                    var r = new TextureRegion
                    {
                        Page = page,
                        Name = re.GetProperty("name").GetString() ?? "",
                        X = re.GetProperty("x").GetInt32(),
                        Y = re.GetProperty("y").GetInt32(),
                        W = re.GetProperty("w").GetInt32(),
                        H = re.GetProperty("h").GetInt32(),
                        Rotated = re.TryGetProperty("rotated", out var ro) && ro.GetBoolean(),
                        Index = re.TryGetProperty("index", out var ix) ? ix.GetInt32() : -1,
                    };
                    int pw = r.PackedW, ph = r.PackedH;
                    r.OffsetX = re.TryGetProperty("offsetX", out var ox) ? ox.GetInt32() : 0;
                    r.OffsetY = re.TryGetProperty("offsetY", out var oy) ? oy.GetInt32() : 0;
                    r.OriginalW = re.TryGetProperty("originalW", out var ow) ? ow.GetInt32() : pw;
                    r.OriginalH = re.TryGetProperty("originalH", out var oh) ? oh.GetInt32() : ph;
                    result.Add(r);
                }
            }
            return result;
        }

        public byte[] Write()
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                w.WriteString("format", "anim2d-pages");
                w.WriteNumber("version", FormatVersion);
                w.WriteNumber("minReader", 1);
                w.WriteStartArray("pages");
                foreach (var page in Pages)
                {
                    w.WriteStartObject();
                    w.WriteString("image", page.ImagePath);
                    w.WriteNumber("width", page.Width);
                    w.WriteNumber("height", page.Height);
                    w.WriteBoolean("premultiplied", page.Premultiplied);
                    w.WriteString("filter", page.Linear ? "linear" : "nearest");
                    w.WriteStartArray("regions");
                    foreach (var r in _regions.Values)
                    {
                        if (r.Page != page) continue;
                        w.WriteStartObject();
                        w.WriteString("name", r.Name);
                        if (r.Index >= 0) w.WriteNumber("index", r.Index);
                        w.WriteNumber("x", r.X); w.WriteNumber("y", r.Y); w.WriteNumber("w", r.W); w.WriteNumber("h", r.H);
                        if (r.Rotated) w.WriteBoolean("rotated", true);
                        if (r.OffsetX != 0 || r.OffsetY != 0 || r.OriginalW != r.PackedW || r.OriginalH != r.PackedH)
                        {
                            w.WriteNumber("offsetX", r.OffsetX); w.WriteNumber("offsetY", r.OffsetY);
                            w.WriteNumber("originalW", r.OriginalW); w.WriteNumber("originalH", r.OriginalH);
                        }
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            return ms.ToArray();
        }
    }
}
