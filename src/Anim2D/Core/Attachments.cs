using System;

namespace Anim2D
{
    /// <summary>Something a slot shows. Attachments are shared data; per-character state lives in the slot.</summary>
    public abstract class Attachment
    {
        public readonly string Name;
        protected Attachment(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }
        public override string ToString() => Name;
    }

    /// <summary>One page image of a texture atlas. <see cref="RendererHandle"/> is set by the renderer that loaded it.</summary>
    public sealed class TexturePage
    {
        public string ImagePath = "";
        public int Width, Height;
        public bool Premultiplied = true;
        public bool Linear = true;
        /// <summary>Opaque texture handle owned by the renderer (for the Sokol renderer: an sg_view id).</summary>
        public uint RendererHandle;
    }

    /// <summary>A packed image inside a <see cref="TexturePage"/>.</summary>
    public sealed class TextureRegion
    {
        public string Name = "";
        public TexturePage Page = null!;
        /// <summary>Rectangle in the page, in pixels, as stored (when rotated, W and H are the page footprint).</summary>
        public int X, Y, W, H;
        /// <summary>True when the image was turned a quarter turn clockwise to pack.</summary>
        public bool Rotated;
        /// <summary>Trim: position of the packed pixels inside the original image (from its bottom-left), and the original size.</summary>
        public int OffsetX, OffsetY, OriginalW, OriginalH;
        /// <summary>Index within an image sequence, or -1.</summary>
        public int Index = -1;

        /// <summary>Packed size in image orientation (undoing the quarter turn).</summary>
        public int PackedW => Rotated ? H : W;
        public int PackedH => Rotated ? W : H;
    }

    /// <summary>A textured rectangle placed relative to its slot's bone.</summary>
    public sealed class RegionAttachment : Attachment
    {
        public float X, Y, Rotation, ScaleX = 1, ScaleY = 1, Width, Height;
        public Rgba Color = Rgba.White;
        /// <summary>Path used to look the image up in the texture pages (defaults to the name).</summary>
        public string Path;
        public TextureRegion? Region;
        public Sequence? Sequence;
        /// <summary>Drawn to fill its bone's layout box (plan M10), sliced into nine bands by <see cref="Slice"/>.</summary>
        public bool FitLayout;
        /// <summary>The fixed bands of a sliced image, in its pixels: corners keep their size, edges and middle stretch.</summary>
        public Edges Slice;

        /// <summary>Corner positions in bone space: bottom-left, bottom-right, top-right, top-left.</summary>
        public readonly float[] Offsets = new float[8];
        /// <summary>Texture coordinates for the same corners.</summary>
        public readonly float[] Uvs = new float[8];

        public RegionAttachment(string name) : base(name) { Path = name; }

        /// <summary>Recomputes <see cref="Offsets"/> and <see cref="Uvs"/>; call after changing any placement field or the region.</summary>
        public void UpdateGeometry() => Compute(Region, Offsets, Uvs);

        /// <summary>Corner offsets and texture coordinates for <paramref name="r"/> (a sequence frame, or the region).</summary>
        public void Compute(TextureRegion? r, Span<float> offsets, Span<float> uvs)
        {
            float w = Width, h = Height;
            float left = -w / 2, bottom = -h / 2, right = w / 2, top = h / 2;
            if (r != null && r.OriginalW > 0 && r.OriginalH > 0)
            {
                // Trimmed images cover only the packed part of the original rectangle.
                float sx = w / r.OriginalW, sy = h / r.OriginalH;
                left = -w / 2 + r.OffsetX * sx;
                bottom = -h / 2 + r.OffsetY * sy;
                right = left + r.PackedW * sx;
                top = bottom + r.PackedH * sy;
            }
            left *= ScaleX; right *= ScaleX; bottom *= ScaleY; top *= ScaleY;

            float rad = Rotation * M.DegRad, cos = MathF.Cos(rad), sin = MathF.Sin(rad);
            float px = X, py = Y;
            offsets[0] = left * cos - bottom * sin + px; offsets[1] = left * sin + bottom * cos + py;
            offsets[2] = right * cos - bottom * sin + px; offsets[3] = right * sin + bottom * cos + py;
            offsets[4] = right * cos - top * sin + px; offsets[5] = right * sin + top * cos + py;
            offsets[6] = left * cos - top * sin + px; offsets[7] = left * sin + top * cos + py;

            if (r == null || r.Page == null || r.Page.Width == 0 || r.Page.Height == 0)
            {
                // Untextured: the full 0..1 square, v pointing down the image.
                uvs[0] = 0; uvs[1] = 1; uvs[2] = 1; uvs[3] = 1; uvs[4] = 1; uvs[5] = 0; uvs[6] = 0; uvs[7] = 0;
                return;
            }
            float pw = r.Page.Width, ph = r.Page.Height;
            float u0 = r.X / pw, v0 = r.Y / ph, u1 = (r.X + r.W) / pw, v1 = (r.Y + r.H) / ph;
            if (!r.Rotated)
            {
                // Page rows run top to bottom: image bottom is v1.
                uvs[0] = u0; uvs[1] = v1;  // bottom-left
                uvs[2] = u1; uvs[3] = v1;  // bottom-right
                uvs[4] = u1; uvs[5] = v0;  // top-right
                uvs[6] = u0; uvs[7] = v0;  // top-left
            }
            else
            {
                // Stored turned a quarter turn clockwise: the image's left edge lies along the page's top edge.
                uvs[0] = u0; uvs[1] = v0;  // bottom-left  -> page top-left
                uvs[2] = u0; uvs[3] = v1;  // bottom-right -> page bottom-left
                uvs[4] = u1; uvs[5] = v1;  // top-right    -> page bottom-right
                uvs[6] = u1; uvs[7] = v0;  // top-left     -> page top-right
            }
        }
    }
}

namespace Anim2D
{
    /// <summary>Frame-by-frame images inside one attachment: frame i uses <see cref="Regions"/>[i].</summary>
    public sealed class Sequence
    {
        public TextureRegion?[] Regions;
        /// <summary>First frame number in the image names (path + number padded to <see cref="Digits"/>).</summary>
        public int Start;
        public int Digits;
        /// <summary>Frame shown in the setup pose.</summary>
        public int SetupIndex;

        public Sequence(int count) { Regions = new TextureRegion?[count]; }

        public string FramePath(string basePath, int index) => basePath + (Start + index).ToString().PadLeft(Digits, '0');
    }

    /// <summary>
    /// A textured triangle mesh. Vertices are either plain points in the slot's bone space, or weighted to several
    /// bones: per vertex a list of (bone, position in that bone's space, weight). Texture coordinates are given in the
    /// original image (0..1) and mapped into the packed page when the region is set.
    /// </summary>
    public sealed class MeshAttachment : Attachment
    {
        public string Path;
        public Rgba Color = Rgba.White;
        public TextureRegion? Region;
        public Sequence? Sequence;

        /// <summary>Unweighted: x, y per vertex. Weighted: bind x, bind y, weight per influence.</summary>
        public float[] Vertices = Array.Empty<float>();
        /// <summary>Null when unweighted. Weighted: per vertex the influence count, then that many bone indices.</summary>
        public int[]? Bones;
        public int VertexCount;
        /// <summary>Texture coordinates in the original image, u, v per vertex (v down).</summary>
        public float[] RegionUvs = Array.Empty<float>();
        /// <summary>Texture coordinates in the page, computed by <see cref="UpdateUvs"/>.</summary>
        public float[] Uvs = Array.Empty<float>();
        public ushort[] Triangles = Array.Empty<ushort>();
        /// <summary>Number of outline vertices (the first ones); editor information.</summary>
        public int HullLength;
        /// <summary>Pairs of vertex indices for edges the editor keeps; editor information.</summary>
        public int[]? Edges;
        /// <summary>Size of the image in world units; editor information.</summary>
        public float Width, Height;

        /// <summary>For a linked mesh: the mesh whose shape it shares.</summary>
        public MeshAttachment? ParentMesh;
        /// <summary>For a linked mesh: whether the parent's vertex keys also move this mesh.</summary>
        public bool InheritDeform = true;

        public MeshAttachment(string name) : base(name) { Path = name; }

        public bool Weighted => (ParentMesh ?? this).Bones != null;

        /// <summary>Length of a slot's deform array for this mesh: 2 per vertex, or 2 per influence when weighted.</summary>
        public int DeformLength
        {
            get
            {
                var src = ParentMesh ?? this;
                return src.Bones == null ? src.VertexCount * 2 : src.Vertices.Length / 3 * 2;
            }
        }

        /// <summary>The mesh whose vertex keys apply to this one.</summary>
        public MeshAttachment DeformSource => ParentMesh != null && InheritDeform ? ParentMesh.DeformSource : this;

        /// <summary>Makes this a linked mesh of <paramref name="parent"/>: shares its shape, shows its own image.</summary>
        public void LinkTo(MeshAttachment parent)
        {
            ParentMesh = parent;
            Vertices = parent.Vertices; Bones = parent.Bones; VertexCount = parent.VertexCount;
            RegionUvs = parent.RegionUvs; Triangles = parent.Triangles; HullLength = parent.HullLength; Edges = parent.Edges;
            Width = parent.Width; Height = parent.Height;
        }

        /// <summary>Maps <see cref="RegionUvs"/> into the page of <paramref name="region"/> (or of <see cref="Region"/>).</summary>
        public void UpdateUvs(TextureRegion? region = null)
        {
            if (Uvs.Length != RegionUvs.Length) Uvs = new float[RegionUvs.Length];
            MapUvs(RegionUvs, region ?? Region, Uvs);
        }

        /// <summary>Maps image texture coordinates into <paramref name="region"/>'s page.</summary>
        public static void MapUvs(ReadOnlySpan<float> regionUvs, TextureRegion? region, Span<float> uvs)
        {
            int n = regionUvs.Length;
            if (region == null || region.Page == null || region.Page.Width == 0)
            {
                regionUvs.CopyTo(uvs);
                return;
            }
            float pw = region.Page.Width, ph = region.Page.Height;
            float ow = region.OriginalW > 0 ? region.OriginalW : region.PackedW;
            float oh = region.OriginalH > 0 ? region.OriginalH : region.PackedH;
            // Trim: the packed pixels start OffsetX from the left and OffsetY from the bottom of the original image.
            float left = region.OffsetX, top = oh - region.OffsetY - region.PackedH;
            for (int i = 0; i < n; i += 2)
            {
                float px = regionUvs[i] * ow - left;        // pixel inside the packed image (image orientation)
                float py = regionUvs[i + 1] * oh - top;
                if (!region.Rotated)
                {
                    uvs[i] = (region.X + px) / pw;
                    uvs[i + 1] = (region.Y + py) / ph;
                }
                else
                {
                    // Stored a quarter turn clockwise: image (x, y) lands at page (H_img - y, x) inside the rect.
                    uvs[i] = (region.X + (region.PackedH - py)) / pw;
                    uvs[i + 1] = (region.Y + px) / ph;
                }
            }
        }

        /// <summary>
        /// Writes world positions (x, y pairs) of every vertex into <paramref name="world"/>, applying the slot's
        /// deform offsets when given.
        /// </summary>
        public void ComputeWorldVertices(SkeletonSlot slot, ReadOnlySpan<float> deform, Span<float> world)
        {
            var src = ParentMesh ?? this;
            var verts = src.Vertices;
            var bones = src.Bones;
            bool useDeform = deform.Length == DeformLength;
            if (bones == null)
            {
                var b = slot.Bone;
                for (int v = 0, i = 0; v < src.VertexCount; v++, i += 2)
                {
                    float x = verts[i], y = verts[i + 1];
                    if (useDeform) { x += deform[i]; y += deform[i + 1]; }
                    world[i] = b.A * x + b.B * y + b.WorldX;
                    world[i + 1] = b.C * x + b.D * y + b.WorldY;
                }
                return;
            }
            var skel = slot.Bone.Skeleton.Bones;
            int bi = 0, fi = 0, di = 0;
            for (int v = 0; v < src.VertexCount; v++)
            {
                int n = bones[bi++];
                float wx = 0, wy = 0;
                for (int k = 0; k < n; k++, fi += 3, di += 2)
                {
                    var b = skel[bones[bi++]];
                    float x = verts[fi], y = verts[fi + 1], w = verts[fi + 2];
                    if (useDeform) { x += deform[di]; y += deform[di + 1]; }
                    wx += (b.A * x + b.B * y + b.WorldX) * w;
                    wy += (b.C * x + b.D * y + b.WorldY) * w;
                }
                world[v * 2] = wx; world[v * 2 + 1] = wy;
            }
        }
    }
}
