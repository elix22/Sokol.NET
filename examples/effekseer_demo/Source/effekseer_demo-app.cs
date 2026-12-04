using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Sokol;
using Sokol.Effects;
using static Sokol.SApp;
using static Sokol.SG;
using static Sokol.SGL;
using static Sokol.SGlue;
using static Sokol.SDebugText;
using static Sokol.SLog;

// Effekseer in Sokol.NET (plan M12): effects made in the Effekseer editor, played and drawn with sokol_gfx.
// The scene (a ground grid) and the effects behind any distortion are drawn into an image; the image goes to the screen and
// the distortion parts bend it (EffekseerRenderer.DrawBack / DrawFront). Tap or click: the next effect plays there.
public static unsafe class EffekseerDemoApp
{
    struct Slot { public EffekseerEffect Effect; public string Name; public Vector3 Position; public EffekseerHandle Handle; public float Idle; }

    static readonly List<Slot> s_slots = new();
    static EffekseerRenderer? s_renderer;
    static sg_pass_action s_sceneAction, s_screenAction;
    static sg_image s_color, s_depth;
    static sg_view s_colorAtt, s_depthAtt, s_colorTex;
    static sg_sampler s_linear;
    static sgl_context s_sceneGl;
    static sgl_pipeline s_blitPip;
    static int s_w, s_h;
    static float s_angle;
    static int s_tapEffect;
    static double s_lastTime;
    static long s_effectBytes;
    static readonly Stopwatch s_clock = Stopwatch.StartNew();

    [UnmanagedCallersOnly]
    static void Init()
    {
        sg_setup(new sg_desc { environment = sglue_environment(), logger = { func = &slog_func } });
        sgl_setup(new sgl_desc_t { logger = { func = &slog_func } });
        var sd = new sdtx_desc_t { logger = { func = &slog_func } };
        sd.fonts[0] = sdtx_font_kc854();
        sdtx_setup(sd);
        SFilesystem.Initialize();

        s_sceneGl = sgl_make_context(new sgl_context_desc_t { color_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8, depth_format = sg_pixel_format.SG_PIXELFORMAT_DEPTH, sample_count = 1 });
        // sokol_gl's default pipeline writes depth: the scene image's quad would hide every effect drawn after it
        var blit = new sg_pipeline_desc();
        blit.depth.write_enabled = false;
        blit.depth.compare = sg_compare_func.SG_COMPAREFUNC_ALWAYS;
        s_blitPip = sgl_make_pipeline(blit);
        s_linear = sg_make_sampler(new sg_sampler_desc { min_filter = sg_filter.SG_FILTER_LINEAR, mag_filter = sg_filter.SG_FILTER_LINEAR, wrap_u = sg_wrap.SG_WRAP_CLAMP_TO_EDGE, wrap_v = sg_wrap.SG_WRAP_CLAMP_TO_EDGE });
        s_sceneAction.colors[0] = new sg_color_attachment_action { load_action = sg_load_action.SG_LOADACTION_CLEAR, clear_value = new sg_color { r = 0.05f, g = 0.06f, b = 0.1f, a = 1 } };
        s_sceneAction.depth = new sg_depth_attachment_action { load_action = sg_load_action.SG_LOADACTION_CLEAR, clear_value = 1 };
        s_screenAction.colors[0].load_action = sg_load_action.SG_LOADACTION_DONTCARE;
        s_screenAction.depth = new sg_depth_attachment_action { load_action = sg_load_action.SG_LOADACTION_CLEAR, clear_value = 1 };

        EffekseerSystem.Init(EffekseerSettings.Default);
        s_renderer = new EffekseerRenderer();
        Add("effects/Laser01.efkefc", "Laser01", new Vector3(-12, 0, 0));
        Add("effects/TriggerLaser.efkefc", "TriggerLaser", new Vector3(-4, 0, 0));
        Add("effects/distortion.efk", "Distortion", new Vector3(4, 2, 0));
        Add("effects/AnimatedModel01.efkefc", "Model", new Vector3(12, 1, 0));
        s_lastTime = s_clock.Elapsed.TotalSeconds;
    }

    static void Add(string path, string name, Vector3 at)
        => s_slots.Add(new Slot { Effect = EffekseerEffect.Load(path), Name = name, Position = at, Handle = EffekseerHandle.Invalid });

    static void Targets(int w, int h)
    {
        if (w == s_w && h == s_h && s_color.id != 0) return;
        if (s_color.id != 0) { sg_destroy_view(s_colorAtt); sg_destroy_view(s_colorTex); sg_destroy_view(s_depthAtt); sg_destroy_image(s_color); sg_destroy_image(s_depth); }
        s_w = w; s_h = h;
        s_color = sg_make_image(new sg_image_desc { usage = { color_attachment = true }, width = w, height = h, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8, sample_count = 1, label = "scene-color" });
        s_depth = sg_make_image(new sg_image_desc { usage = { depth_stencil_attachment = true }, width = w, height = h, pixel_format = sg_pixel_format.SG_PIXELFORMAT_DEPTH, sample_count = 1, label = "scene-depth" });
        s_colorAtt = sg_make_view(new sg_view_desc { color_attachment = { image = s_color } });
        s_depthAtt = sg_make_view(new sg_view_desc { depth_stencil_attachment = { image = s_depth } });
        s_colorTex = sg_make_view(new sg_view_desc { texture = { image = s_color } });
    }

    static (Matrix4x4 view, Matrix4x4 proj) Camera()
    {
        float aspect = sapp_widthf() / Math.Max(1f, sapp_heightf());
        // far enough back that the row of effects fits a portrait phone too
        float dist = aspect < 1 ? 34f / aspect : 34f;
        var eye = new Vector3(MathF.Sin(s_angle) * dist, 10, MathF.Cos(s_angle) * dist);
        return (Matrix4x4.CreateLookAt(eye, new Vector3(0, 2, 0), Vector3.UnitY),
                Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, aspect, 0.5f, 500f));
    }

    [UnmanagedCallersOnly]
    static void Frame()
    {
        double now = s_clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(0.1, now - s_lastTime);
        s_lastTime = now;
        SFilesystem.Update();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        EffekseerSystem.Update(dt);
        s_effectBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        s_angle += dt * 0.15f;

        // replay each effect a moment after it ends
        for (int i = 0; i < s_slots.Count; i++)
        {
            var s = s_slots[i];
            if (s.Effect.IsReady && !s.Handle.Exists)
            {
                s.Idle += dt;
                if (s.Idle > 0.6f) { s.Handle = s.Effect.Play(s.Position); s.Idle = 0; }
            }
            s_slots[i] = s;
        }

        int w = sapp_width(), h = sapp_height();
        Targets(w, h);
        var (view, proj) = Camera();
        var vp = view * proj;

        // 1. the scene and the effects behind the distortion, into the scene image
        sgl_set_context(s_sceneGl);
        sgl_defaults();
        sgl_matrix_mode_projection();
        sgl_load_matrix(in vp.M11);
        sgl_begin_lines();
        for (int i = -20; i <= 20; i += 2)
        {
            byte c = (byte)(i == 0 ? 140 : 60);
            sgl_v3f_c3b(i, 0, -20, c, c, (byte)(c + 30)); sgl_v3f_c3b(i, 0, 20, c, c, (byte)(c + 30));
            sgl_v3f_c3b(-20, 0, i, c, c, (byte)(c + 30)); sgl_v3f_c3b(20, 0, i, c, c, (byte)(c + 30));
        }
        sgl_end();
        sg_begin_pass(new sg_pass { action = s_sceneAction, attachments = { colors = { [0] = s_colorAtt }, depth_stencil = s_depthAtt } });
        sgl_context_draw(s_sceneGl);
        s_renderer!.Format = new EffekseerPassFormat { Color = sg_pixel_format.SG_PIXELFORMAT_RGBA8, Depth = sg_pixel_format.SG_PIXELFORMAT_DEPTH, Samples = 1 };
        long a1 = GC.GetAllocatedBytesForCurrentThread();
        s_renderer.DrawBack(view, proj);
        s_effectBytes += GC.GetAllocatedBytesForCurrentThread() - a1;
        sg_end_pass();

        // 2. the scene image on the screen, then the distortion parts bending it
        sgl_set_context(sgl_default_context());
        sgl_defaults();
        sgl_load_pipeline(s_blitPip);
        sgl_enable_texture();
        sgl_texture(s_colorTex, s_linear);
        bool gl = sg_query_backend() == sg_backend.SG_BACKEND_GLCORE || sg_query_backend() == sg_backend.SG_BACKEND_GLES3;
        float v0 = gl ? 1 : 0, v1 = gl ? 0 : 1;   // GL keeps render targets bottom-up
        sgl_begin_quads();
        sgl_v2f_t2f(-1, 1, 0, v0); sgl_v2f_t2f(1, 1, 1, v0); sgl_v2f_t2f(1, -1, 1, v1); sgl_v2f_t2f(-1, -1, 0, v1);
        sgl_end();

        sdtx_canvas(w / 2f, h / 2f);
        sdtx_origin(1, 1);
        sdtx_color3b(230, 230, 240);
        sdtx_puts("Effekseer in Sokol.NET\n\n");
        foreach (var s in s_slots)
            sdtx_puts($"{s.Name,-13}{(s.Effect.IsReady ? $"{s.Handle.Particles,4} particles" : s.Effect.State.ToString())}\n");
        sdtx_puts("\nTap: play an effect there");

        TestHook.BeforeScreenPass(now);
        ScreenCapture.BeginFrame(s_screenAction);
        sgl_draw();
        s_renderer.Format = EffekseerPassFormat.Swapchain;
        long a2 = GC.GetAllocatedBytesForCurrentThread();
        s_renderer.DrawFront(s_colorTex);
        s_effectBytes += GC.GetAllocatedBytesForCurrentThread() - a2;
        sdtx_draw();
        sg_end_pass();
        ScreenCapture.Commit();
        int particles = 0;
        foreach (var sl in s_slots) particles += sl.Handle.Particles;
        TestHook.AfterFrame(now, dt, s_clock.Elapsed.TotalSeconds - now, particles, s_effectBytes);
    }

    [UnmanagedCallersOnly]
    static void Event(sapp_event* e)
    {
        float x, y;
        if (e->type == sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN) { x = e->mouse_x; y = e->mouse_y; }
        else if (e->type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN && e->num_touches > 0) { x = e->touches[0].pos_x; y = e->touches[0].pos_y; }
        else return;
        // the ground point under the tap
        var (view, proj) = Camera();
        if (!Matrix4x4.Invert(view * proj, out var inv)) return;
        float nx = x / sapp_widthf() * 2 - 1, ny = 1 - y / sapp_heightf() * 2;
        var a = Vector4.Transform(new Vector4(nx, ny, 0, 1), inv);
        var b = Vector4.Transform(new Vector4(nx, ny, 1, 1), inv);
        var p0 = new Vector3(a.X, a.Y, a.Z) / a.W;
        var p1 = new Vector3(b.X, b.Y, b.Z) / b.W;
        if (MathF.Abs(p1.Y - p0.Y) < 1e-5f) return;
        float t = -p0.Y / (p1.Y - p0.Y);
        if (t < 0) return;
        var ground = p0 + (p1 - p0) * t;
        var slot = s_slots[s_tapEffect++ % s_slots.Count];
        if (slot.Effect.IsReady) slot.Effect.Play(ground);
    }

    [UnmanagedCallersOnly]
    static void Cleanup()
    {
        s_renderer?.Dispose();
        EffekseerSystem.Shutdown();
        SFilesystem.Shutdown();
        ScreenCapture.Shutdown();
        sdtx_shutdown();
        sgl_shutdown();
        sg_shutdown();
        if (Debugger.IsAttached) Environment.Exit(0);
    }

    public static sapp_desc sokol_main()
    {
        return new sapp_desc
        {
            init_cb = &Init,
            frame_cb = &Frame,
            event_cb = &Event,
            cleanup_cb = &Cleanup,
            width = 1280,
            height = 720,
            sample_count = 4,
            window_title = "Effekseer (Sokol.NET)",
            icon = { sokol_default = true },
            logger = { func = &slog_func },
        };
    }
}
