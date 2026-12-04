using System;
using System.Collections.Generic;
using static Sokol.Effekseer;
using static Sokol.SG;

namespace Sokol.Effects
{
    /// <summary>
    /// A model an effect draws (an .efkmodel file, or one Effekseer generates): its vertices and faces in sokol_gfx buffers,
    /// one range a frame for animated models. Vertices are packed for the model shaders (shaders/effekseer.glsl):
    /// position + u, normal + v, binormal, tangent, colour, 80 bytes.
    /// </summary>
    internal sealed unsafe class EffekseerModel : IDisposable
    {
        public const int VertexStride = 80;
        public sg_buffer Vertices, Indices;
        /// <summary>Per frame: the first vertex, the first index and the index count.</summary>
        public readonly List<(int Vertex, int Index, int Count)> Frames = new();

        public void Dispose()
        {
            if (Vertices.id != 0) sg_destroy_buffer(Vertices);
            if (Indices.id != 0) sg_destroy_buffer(Indices);
            Vertices = default; Indices = default;
        }

        /// <summary>Reads an .efkmodel file (versions 0 to 6), as the plugin's model reader does.</summary>
        public static EffekseerModel? FromFile(byte[] file)
        {
            try
            {
                int o = 0;
                int version = BitConverter.ToInt32(file, o); o += 4;
                int vsize = version < 1 ? 56 : version >= 6 ? 68 : 60;
                if (version == 2 || version >= 5) o += 4;                 // scale
                o += 4;                                                    // model count
                int frames = 1;
                if (version >= 5) { frames = BitConverter.ToInt32(file, o); o += 4; }
                var verts = new List<float>();
                var idx = new List<uint>();
                var model = new EffekseerModel();
                int vbase = 0;
                for (int f = 0; f < frames; f++)
                {
                    int vc = BitConverter.ToInt32(file, o); o += 4;
                    for (int i = 0; i < vc; i++, o += vsize)
                    {
                        fixed (byte* p = &file[o])
                        {
                            float* v = (float*)p;   // position, normal, binormal, tangent, uv1 [, uv2] [, rgba8]
                            float r = 1, g = 1, b = 1, a = 1;
                            if (version >= 1)
                            {
                                byte* c = p + (version >= 6 ? 64 : 56);
                                r = c[0] / 255f; g = c[1] / 255f; b = c[2] / 255f; a = c[3] / 255f;
                            }
                            Add(verts, v[0], v[1], v[2], v[12], v[3], v[4], v[5], v[13], v[6], v[7], v[8], v[9], v[10], v[11], r, g, b, a);
                        }
                    }
                    int fc = BitConverter.ToInt32(file, o); o += 4;
                    model.Frames.Add((vbase, idx.Count, fc * 3));
                    for (int i = 0; i < fc * 3; i++, o += 4) idx.Add((uint)BitConverter.ToInt32(file, o));
                    vbase += vc;
                }
                model.Upload(verts, idx);
                return model;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>A model Effekseer generated (a procedural model).</summary>
        public static EffekseerModel FromMesh(EffekseerModelVertex* vs, int vc, EffekseerModelFace* fs, int fc)
        {
            var verts = new List<float>(vc * 20);
            for (int i = 0; i < vc; i++)
            {
                ref var v = ref vs[i];
                Add(verts, v.Position[0], v.Position[1], v.Position[2], v.UV1[0], v.Normal[0], v.Normal[1], v.Normal[2], v.UV1[1],
                    v.Binormal[0], v.Binormal[1], v.Binormal[2], v.Tangent[0], v.Tangent[1], v.Tangent[2],
                    v.VColor[0] / 255f, v.VColor[1] / 255f, v.VColor[2] / 255f, v.VColor[3] / 255f);
            }
            var idx = new List<uint>(fc * 3);
            for (int i = 0; i < fc; i++) { idx.Add((uint)fs[i].Indexes[0]); idx.Add((uint)fs[i].Indexes[1]); idx.Add((uint)fs[i].Indexes[2]); }
            var model = new EffekseerModel();
            model.Frames.Add((0, 0, fc * 3));
            model.Upload(verts, idx);
            return model;
        }

        static void Add(List<float> to, float px, float py, float pz, float u, float nx, float ny, float nz, float v,
                        float bx, float by, float bz, float tx, float ty, float tz, float r, float g, float b, float a)
        {
            to.Add(px); to.Add(py); to.Add(pz); to.Add(u);
            to.Add(nx); to.Add(ny); to.Add(nz); to.Add(v);
            to.Add(bx); to.Add(by); to.Add(bz); to.Add(0);
            to.Add(tx); to.Add(ty); to.Add(tz); to.Add(0);
            to.Add(r); to.Add(g); to.Add(b); to.Add(a);
        }

        void Upload(List<float> verts, List<uint> idx)
        {
            if (verts.Count == 0 || idx.Count == 0) return;
            var va = verts.ToArray();
            var ia = idx.ToArray();
            fixed (float* v = va)
                Vertices = sg_make_buffer(new sg_buffer_desc { usage = { vertex_buffer = true, immutable = true }, data = new sg_range { ptr = v, size = (nuint)(va.Length * 4) }, label = "efk-model-vertices" });
            fixed (uint* i = ia)
                Indices = sg_make_buffer(new sg_buffer_desc { usage = { index_buffer = true, immutable = true }, data = new sg_range { ptr = i, size = (nuint)(ia.Length * 4) }, label = "efk-model-indices" });
        }
    }
}
