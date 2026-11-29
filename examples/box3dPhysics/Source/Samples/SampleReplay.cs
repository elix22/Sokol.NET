// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_replay.cpp
using System.Runtime.CompilerServices;
using System.Text;

namespace Box3DSamples.Samples.Replay;

// Whole-recording query index, built lazily by scanning the player once. Backs the search box.
struct QueryIndexRow
{
    public int frame;
    public b3RecQueryType type;
    public int kindOrdinal;
    public int instance; // occurrence among same-key queries in its frame
    public ulong key;
    public ulong id;
    public string? name; // decoded from the player's tag table, stable for the player's lifetime
    public b3QueryFilter filter;
    public b3Pos origin;
    public int hitCount;
    public string text;  // the searchable row text, formatted once at build time (C formats it every draw)
    public string label; // text + the ###qr id
}

enum SelectionKind
{
    SelNone,
    SelBody,
    SelShape,
    SelJoint,
    SelQuery,
}

// Plays back a .b3rec recording by driving the keyframe player one recorded step at a time and
// drawing the replayed world. The player owns the world, so the base sample world is left empty and
// unused. Mouse picking only reads the world (no drag joint), since mutating it would diverge the
// replay from the recording.
//
// The UI is spread across three surfaces, matching Box2D's viewer:
//   - right info panel (DrawControls): Show Timeline button, view toggles, frame counter, and the
//     selection detail
//   - left Outline window (DrawSampleWindows): the recorded scene tree
//   - Timeline tab in the metrics drawer (DrawMetricsTab): transport, scrubber, keyframe readout
public unsafe class ReplayViewer : Sample
{
    // Inspector readout names
    static string ReplayBodyTypeName(b3BodyType type)
    {
        switch (type)
        {
            case b3_staticBody:
                return "static";
            case b3_kinematicBody:
                return "kinematic";
            case b3_dynamicBody:
                return "dynamic";
            default:
                return "?";
        }
    }

    static string ReplayShapeTypeName(b3ShapeType type)
    {
        switch (type)
        {
            case b3_sphereShape:
                return "sphere";
            case b3_capsuleShape:
                return "capsule";
            case b3_hullShape:
                return "hull";
            case b3_meshShape:
                return "mesh";
            case b3_heightShape:
                return "height field";
            case b3_compoundShape:
                return "compound";
            default:
                return "?";
        }
    }

    static string ReplayJointTypeName(b3JointType type)
    {
        switch (type)
        {
            case b3_parallelJoint:
                return "parallel";
            case b3_distanceJoint:
                return "distance";
            case b3_filterJoint:
                return "filter";
            case b3_motorJoint:
                return "motor";
            case b3_prismaticJoint:
                return "prismatic";
            case b3_revoluteJoint:
                return "revolute";
            case b3_sphericalJoint:
                return "spherical";
            case b3_weldJoint:
                return "weld";
            case b3_wheelJoint:
                return "wheel";
            case b3_moverJoint:
                return "mover";
            case b3_pogoJoint:
                return "pogo";
            case b3_motionLockJoint:
                return "motion lock";
            case b3_tireJoint:
                return "tire";
            default:
                return "?";
        }
    }

    static string ReplayQueryTypeName(b3RecQueryType type)
    {
        switch (type)
        {
            case b3RecQueryType.b3_recQueryOverlapAABB:
                return "overlap AABB";
            case b3RecQueryType.b3_recQueryOverlapShape:
                return "overlap shape";
            case b3RecQueryType.b3_recQueryCastRay:
                return "cast ray";
            case b3RecQueryType.b3_recQueryCastShape:
                return "cast shape";
            case b3RecQueryType.b3_recQueryCastRayClosest:
                return "cast ray closest";
            case b3RecQueryType.b3_recQueryCastMover:
                return "cast mover";
            case b3RecQueryType.b3_recQueryCollideMover:
                return "collide mover";
            default:
                return "?";
        }
    }

    // Number of b3RecQueryType values, for per-kind bookkeeping in the outline and search.
    const int ReplayQueryTypeCount = 7;

    // Outline text and the 3D overlay share one color per query kind, so a row reads as the geometry it
    // draws. Matches the colors b3RecPlayer_DrawFrameQueries paints with.
    static b3HexColor QueryKindColor(b3RecQueryType type)
    {
        switch (type)
        {
            case b3RecQueryType.b3_recQueryCastRay:
            case b3RecQueryType.b3_recQueryCastRayClosest:
                return b3_colorYellow;
            case b3RecQueryType.b3_recQueryCastShape:
                return b3_colorSkyBlue;
            case b3RecQueryType.b3_recQueryCastMover:
                return b3_colorLightSkyBlue;
            case b3RecQueryType.b3_recQueryCollideMover:
                return b3_colorTan;
            default:
                return b3_colorLimeGreen; // overlap AABB and overlap shape
        }
    }

    // Case-insensitive substring test for the query search box.
    static bool ContainsNoCase(string haystack, string needle)
    {
        if (needle.Length == 0)
        {
            return true;
        }
        for (int start = 0; start < haystack.Length; ++start)
        {
            int h = start;
            int n = 0;
            while (h < haystack.Length && n < needle.Length && char.ToLowerInvariant(haystack[h]) == char.ToLowerInvariant(needle[n]))
            {
                ++h;
                ++n;
            }
            if (n == needle.Length)
            {
                return true;
            }
        }
        return false;
    }

    // Compose a query's display label from its caller id and label, falling back to kind and per-kind
    // ordinal when untagged. e.g. "bullet (53)", "bullet", "#53", or "cast ray #0".
    static string FormatQueryLabel(string? name, ulong id, b3RecQueryType type, int kindOrdinal)
    {
        if (name != null && id != 0)
        {
            return CFormat.Format("%s (%llu)", name, id);
        }
        else if (name != null)
        {
            return name;
        }
        else if (id != 0)
        {
            return CFormat.Format("#%llu", id);
        }
        else
        {
            return CFormat.Format("%s #%d", ReplayQueryTypeName(type), kindOrdinal);
        }
    }

    public ReplayViewer(SampleContext context) : base(context)
    {
        m_player = IntPtr.Zero;
        m_replayWorldId = b3_nullWorldId;
        m_info = default;
        m_speed = 1.0f;
        m_frameAccumulator = 0.0f;
        m_loop = false;
        m_subStepOnCreate = false;
        m_selKind = SelectionKind.SelNone;
        m_selBodyOrdinal = -1;
        m_selSlot = -1;
        m_selQuery = -1;
        m_selQueryKey = 0;
        m_selQueryLabel = "";
        m_selQueryKind = b3RecQueryType.b3_recQueryOverlapAABB;
        m_selQueryKindOrdinal = -1;
        m_selQueryInstance = 0;
        m_hoverQuery = -1;
        m_revealSelection = false;
        m_drawAllQueries = false;
        m_followSelection = false;
        m_queryIndexBuilt = false;
        m_querySearch = "";
        m_querySearchKind = 0;
        m_querySearchMinHits = 0;
        m_requestLoadPopup = false;
        m_generating = false;
        m_popupBudgetMB = m_context.replayKeyframeBudgetMB;
        m_popupMinInterval = m_context.replayKeyframeMinInterval;
        m_status = "";

        if (context.restart == false)
        {
            m_camera.SetView(30.0f, 22.0f, 14.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_prevShowMetrics = m_context.showMetrics;
        m_context.showMetrics = true;
        m_selectTimelineTab = true;

        // Z-up is a replay-only view choice and has no toggle elsewhere, so restore it on exit
        // rather than leak a tilted view into the next sample.
        m_prevViewZUp = m_context.viewZUp;

        m_path = m_context.replayFile ?? "";

        // A fresh open gathers the keyframe policy through the Load popup, then pre-generates every
        // keyframe behind a progress bar. A restart reuses the persisted policy and fills the ring
        // lazily so R stays quick.
        if (context.restart == false)
        {
            if (m_path.Length > 0)
            {
                m_requestLoadPopup = true;
            }
            else
            {
                m_status = "Open recording from Replay menu";
            }
        }
        else
        {
            CreatePlayer();
        }
    }

    public override void Dispose()
    {
        // Runs before the base destructor, which destroys the (empty) base world and resets the
        // debug-shape pool. Destroying the player here releases the replay world's pool entries first.
        ClosePlayer();
        m_context.showMetrics = m_prevShowMetrics;
        m_context.viewZUp = m_prevViewZUp;
        base.Dispose();
    }

    void ClosePlayer()
    {
        if (m_player != IntPtr.Zero)
        {
            b3DestroyPlayer(m_player);
            m_player = IntPtr.Zero;
        }
        m_replayWorldId = b3_nullWorldId;
        SetSelectedBody(b3_nullBodyId);
        m_selKind = SelectionKind.SelNone;
        m_selBodyOrdinal = -1;
        m_selSlot = -1;
        m_selQuery = -1;
        m_selQueryKey = 0;
        m_selQueryLabel = "";
        m_selQueryKindOrdinal = -1;
        m_selQueryInstance = 0;
        m_queryIndexBuilt = false;
        m_queryIndex.Clear();
        m_bodyOpen.Clear();
    }

    // Load m_path into a fresh player and adopt its world. Sets m_status on any failure: missing
    // file, bad header, or deserialization error. Pre-generation of the keyframe ring is done by the
    // Load popup, not here, so the open stays responsive.
    void CreatePlayer()
    {
        ClosePlayer();

        if (m_path.Length == 0)
        {
            m_status = "Open recording from Replay menu";
            return;
        }

        // The player copies the bytes, so the recording can be freed right away. Replaying at the host
        // worker count makes the per-step StateHash check double as a cross-thread determinism test.
        IntPtr recording = b3LoadRecordingFromFile(m_path);
        if (recording != IntPtr.Zero)
        {
            m_player = b3CreatePlayer(b3Recording_GetData(recording), b3Recording_GetSize(recording), m_context.workerCount);
            b3DestroyRecording(recording);
        }
        else
        {
            m_player = IntPtr.Zero;
        }

        m_frameAccumulator = 0.0f;

        if (m_player == IntPtr.Zero)
        {
            m_info = default;
            m_status = "failed to open file";
            return;
        }

        // Honor the persisted keyframe policy before any stepping captures keyframes.
        nuint bytes = (nuint)m_context.replayKeyframeBudgetMB * 1024u * 1024u;
        b3RecPlayer_SetKeyframePolicy(m_player, bytes, m_context.replayKeyframeMinInterval);

        // Wire the renderer's debug-shape callbacks into the player's world. Without them the replay
        // world has no GPU mesh handles and draws nothing. This rebuilds the world and rewinds to
        // frame 0, so adopt the world id afterward.
        b3WorldDef defTemplate = b3DefaultWorldDef();
        AttachToWorldDef(ref defTemplate);
        b3RecPlayer_SetDebugShapeCallbacks(m_player, defTemplate.createDebugShape, defTemplate.destroyDebugShape,
                                           defTemplate.userDebugShapeContext);

        m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
        m_info = b3RecPlayer_GetInfo(m_player);
        m_status = "loaded";

        // Frame the recorded motion on a fresh open. A restart keeps the user's current camera.
        if (m_context.restart == false)
        {
            FrameRecording();
        }
    }

    // Fit the view to the recorded bounds for the current up axis. The player applies the recording's
    // length scale on load, so frame against the same sim->display transform the frame loop uses, or
    // the fit lands at the wrong distance. Reused on a Z-up toggle, where the transform rotates about
    // the sim origin and would otherwise swing the bounds out of view. An empty extent means an older
    // recording with no bounds record, so leave the default view.
    void FrameRecording()
    {
        if (m_player == IntPtr.Zero)
        {
            return;
        }

        b3Vec3 extent = b3Sub(m_info.bounds.upperBound, m_info.bounds.lowerBound);
        if (extent.x > 0.0f || extent.y > 0.0f || extent.z > 0.0f)
        {
            m_camera.SetRenderTransform(b3GetLengthUnitsPerMeter(), m_context.viewZUp);
            float aspect = m_camera.m_height > 0 ? (float)m_camera.m_width / (float)m_camera.m_height : 1.0f;
            m_camera.Frame(m_info.bounds, aspect, 0.75f);

            // The bounds include static geometry, and a large ground plate can push the fit past the
            // draw distance, which culls the whole scene. Pull in so the middle of the scene still draws.
            float maxRadius = 0.75f * m_context.drawDistance;
            if (m_camera.m_radius > maxRadius)
            {
                m_camera.SetOrbit(m_camera.m_yaw, m_camera.m_pitch, maxRadius);
            }
        }
    }

    static readonly char[] s_pathSeparators = { '\\', '/' };

    // Modal shown after the Replay menu picks a file: choose the keyframe budget and min interval,
    // then Load creates the player and pre-generates the whole ring behind a progress bar. Drawn from
    // DrawSampleWindows, which runs inside the UI frame (Step does not in Box3D).
    void DrawLoadPopup()
    {
        const string popupId = "Load Replay";

        if (m_requestLoadPopup)
        {
            m_requestLoadPopup = false;
            m_popupBudgetMB = m_context.replayKeyframeBudgetMB;
            m_popupMinInterval = m_context.replayKeyframeMinInterval;
            UI.OpenPopup(popupId);
        }

        // The facade's BeginPopup shows the (empty) window even for a closed popup, and a pending
        // SetNextWindowSize would carry over to the next window, so only go on while it is open.
        if (UI.IsPopupOpen(popupId) == false)
        {
            return;
        }

        // C: centered at (0.5 w, 0.35 h), which is the Shell's default popup placement; 26 em wide, auto height.
        float fontSize = UI.GetFontSize();
        UI.SetNextWindowSize(MathF.Min(26.0f * fontSize, Shell.LogicalWidth - 16.0f), 13.0f * fontSize);

        if (UI.BeginPopupModal(popupId) == false)
        {
            return;
        }

        // Show just the file name, paths run long.
        int slash = m_path.LastIndexOfAny(s_pathSeparators);
        UI.TextDisabled("File:");
        UI.SameLine();
        UI.TextUnformatted(slash >= 0 ? m_path.Substring(slash + 1) : m_path);
        UI.Separator();

        if (m_generating)
        {
            // Step forward in wall-clock slices so the bar animates. Forward stepping captures
            // keyframes at the interval; a restart then returns to frame 0 with the ring kept.
            ulong ticks = b3GetTicks();
            while (b3RecPlayer_IsAtEnd(m_player) == false && b3GetMilliseconds(ticks) < 12.0f)
            {
                b3RecPlayer_StepFrame(m_player);
            }

            int frame = b3RecPlayer_GetFrame(m_player);
            int total = m_info.frameCount > 0 ? m_info.frameCount : 1;
            float frac = frame >= total ? 1.0f : (float)frame / (float)total;
            string overlay = CFormat.Format("%d / %d", frame, m_info.frameCount);
            UI.TextUnformatted("Generating keyframes");
            UI.ProgressBar(frac, overlay);
            // The facade's progress bar draws no overlay text, so the frame readout goes on its own line.
            UI.TextDisabled("%s", overlay);

            if (b3RecPlayer_IsAtEnd(m_player))
            {
                b3RecPlayer_Restart(m_player);
                m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
                m_generating = false;
                m_context.pause = true;
                UI.CloseCurrentPopup();
            }

            UI.EndPopup();
            return;
        }

        UI.PushItemWidth(10.0f * fontSize);
        UI.SliderInt("Memory budget (MB)", ref m_popupBudgetMB, 128, 8 * 1024);
        UI.SliderInt("Min sample interval", ref m_popupMinInterval, 8, 256);
        UI.PopItemWidth();

        // Surface a failed open inline so Load can be retried.
        if (m_status.Length != 0 && m_status != "loaded")
        {
            UI.TextColored(b3_colorRed, "%s", m_status);
        }

        UI.Separator();
        if (UI.Button("Load"))
        {
            // Commit the choices so they persist, build the player under that policy, then start
            // pre-generation. An empty recording has nothing to generate.
            m_context.replayKeyframeBudgetMB = m_popupBudgetMB;
            m_context.replayKeyframeMinInterval = m_popupMinInterval;
            CreatePlayer();
            if (m_player != IntPtr.Zero)
            {
                m_generating = m_info.frameCount > 0;
                if (m_generating == false)
                {
                    UI.CloseCurrentPopup();
                }
            }
        }
        UI.SameLine();
        if (UI.Button("Cancel"))
        {
            UI.CloseCurrentPopup();
        }

        UI.EndPopup();
    }

    // Advance one recorded step and keep the world pointer current (stable forward, refreshed cheaply).
    // Staged first parks at a frame's pre-integration pose when it spawns bodies, so the creation
    // transform is drawn before the solver moves them; the next advance runs the step.
    void AdvanceOne(bool staged)
    {
        if (staged)
        {
            b3RecPlayer_SubStepFrame(m_player);
        }
        else
        {
            b3RecPlayer_StepFrame(m_player);
        }
        m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
    }

    // Jump to a recorded frame. Rewinds through the nearest keyframe, so a backward hop costs the
    // re-simulation from there.
    void SeekTo(int frame)
    {
        b3RecPlayer_SeekFrame(m_player, frame);
        m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
        m_frameAccumulator = 0.0f;
    }

    // , steps backward. Forward is the global single step on . so it works in every sample, and the
    // step count lands in the context. Shift moves five frames, matching that key. Esc drops the
    // selection.
    public override void Keyboard(int key, int action, int mods)
    {
        if (m_generating)
        {
            return;
        }

        if (m_player == IntPtr.Zero || action != ACTION_PRESS || (mods & (MOD_CTRL | MOD_ALT)) != 0)
        {
            return;
        }

        if (key == KEY_ESCAPE)
        {
            m_selKind = SelectionKind.SelNone;
        }
        else if (key == KEY_COMMA)
        {
            int back = (mods & MOD_SHIFT) != 0 ? 5 : 1;
            SeekTo(b3RecPlayer_GetFrame(m_player) - back);
            m_context.pause = true;
        }
    }

    public override void Step()
    {
        SetDrawOrigin(m_camera.DrawOrigin());

        // Generation runs inside the UI frame (DrawLoadPopup). While it fast-forwards, the world is
        // mid-replay, so hold off drawing it.
        if (m_generating)
        {
            m_stepCount = m_player != IntPtr.Zero ? b3RecPlayer_GetFrame(m_player) : 0;
            return;
        }

        if (m_player != IntPtr.Zero)
        {
            if (m_context.singleStep > 0)
            {
                // Stepping takes over from playback, like the transport buttons.
                m_context.singleStep = b3MaxInt(0, m_context.singleStep - 1);
                m_context.pause = true;
                if (b3RecPlayer_IsAtEnd(m_player) == false)
                {
                    AdvanceOne(m_subStepOnCreate);
                }
                m_frameAccumulator = 0.0f;
            }
            else if (m_context.pause == false)
            {
                // Speed scales recorded steps per display frame.
                m_frameAccumulator += m_speed;
                while (m_frameAccumulator >= 1.0f)
                {
                    m_frameAccumulator -= 1.0f;
                    if (b3RecPlayer_IsAtEnd(m_player))
                    {
                        if (m_loop)
                        {
                            b3RecPlayer_Restart(m_player);
                            m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
                        }
                        else
                        {
                            m_frameAccumulator = 0.0f;
                            break;
                        }
                    }
                    AdvanceOne(false);
                }
            }

            // Keep the info panel "step N" line on the replay frame.
            m_stepCount = b3RecPlayer_GetFrame(m_player);
        }

        if (B3_IS_NULL(m_replayWorldId))
        {
            DrawScreenStringFormat(5, m_textLine, MakeColor(b3_colorLightGray), m_status);
            return;
        }

        // Retarget after the frame advances so the follow reads the pose about to be drawn, and before
        // the cull box below is taken, since both it and the draw origin hang off the eye.
        if (UpdateFollowCamera())
        {
            SetDrawOrigin(m_camera.DrawOrigin());
        }

        // Draw the replay world through the same adapter path the live samples use.
        b3DebugDraw debugDraw;
        MakeDebugDraw(out debugDraw);
        ApplyGuiFlags(ref debugDraw);
        b3AABB drawBox = m_camera.DrawBounds(); // view-distance box in length units around the eye

        // Reach past the view box for casters between it and the sun, see Sample::Draw.
        Mat4 viewInv = m_camera.ViewInverse();
        Mat4 projInv = m_camera.ProjInverse();
        GetShadowCasterBounds(in viewInv, in projInv, out b3Vec3 casterLo, out b3Vec3 casterHi);
        b3AABB casterBox = b3OffsetAABB(AABB(casterLo, casterHi), m_camera.DrawOrigin());

        debugDraw.drawingBounds.lowerBound = b3Min(drawBox.lowerBound, casterBox.lowerBound);
        debugDraw.drawingBounds.upperBound = b3Max(drawBox.upperBound, casterBox.upperBound);

        SetViewBounds(drawBox);

        // Drive the shared outline highlight from the selection. A shape selection outlines that
        // shape alone, a body selection outlines the whole body. Set before the draw so the mask
        // is filled by the draw callback. Following already centers the selection, so the outline
        // would only wrap and obscure the thing being watched.
        if (m_followSelection)
        {
            ClearSelection();
        }
        else if (m_selKind == SelectionKind.SelShape)
        {
            SetSelectedShape(SelectedShape());
        }
        else if (m_selKind == SelectionKind.SelBody)
        {
            SetSelectedBody(SelectedBody());
        }
        else
        {
            ClearSelection();
        }

        b3World_Draw(m_replayWorldId, &debugDraw, B3_DEFAULT_MASK_BITS);

        // Overlay query geometry and recorded hits on top of the world. The toggle draws every recorded
        // query, otherwise just the selected one. Re-resolve the pinned query to this frame so a repeated
        // query keeps drawing as the recording steps; it vanishes only on a frame that does not issue it.
        m_selQuery = m_selKind == SelectionKind.SelQuery ? ResolveSelectedQuery() : -1;
        if (m_drawAllQueries)
        {
            // Draw all, emphasizing the selected one so it stands out from the crowd.
            b3RecPlayer_DrawFrameQueries(m_player, &debugDraw, -1, m_selQuery);
        }
        else if (m_selQuery >= 0)
        {
            b3RecPlayer_DrawFrameQueries(m_player, &debugDraw, m_selQuery, m_selQuery);
        }

        // Light up the query row under the cursor even when it is not the pinned one. Set during the
        // outline draw, so the highlight trails the cursor by a frame, which is invisible in practice.
        // Keep passing the selected index so hovering the selected query does not repaint over its
        // emphasis color with the kind color.
        if (m_hoverQuery >= 0)
        {
            b3RecPlayer_DrawFrameQueries(m_player, &debugDraw, m_hoverQuery, m_selQuery);
        }
    }

    // A replay re-runs recorded inputs, so the live solver sliders would do nothing. This also hides
    // the Solver and Recording sections in the right info panel.
    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool HasProfile()
    {
        return false;
    }

    // The base world before a recording is open
    public override b3WorldId GetMetricsWorldId()
    {
        return B3_IS_NON_NULL(m_replayWorldId) ? m_replayWorldId : m_worldId;
    }

    // Wider than the default so the detail pane, hosted in the info panel, has room for ids and vectors.
    public override float InfoPanelWidthEm()
    {
        return 24.0f;
    }

    // F frames the selected query by its recorded world-space bounds. Absent this frame, fall through
    // to the body paths.
    public override bool FocusBounds(out b3AABB bounds)
    {
        bounds = default;

        // A shape selection frames that shape alone, finer than its whole body.
        if (m_selKind == SelectionKind.SelShape)
        {
            b3ShapeId shape = SelectedShape();
            if (b3Shape_IsValid(shape))
            {
                bounds = b3Shape_GetAABB(shape);
                return true;
            }
        }
        if (m_selKind != SelectionKind.SelQuery || m_player == IntPtr.Zero)
        {
            return false;
        }
        int sel = ResolveSelectedQuery();
        if (sel < 0)
        {
            return false;
        }
        bounds = b3RecPlayer_GetFrameQuery(m_player, sel).aabb;
        return true;
    }

    // Frame the selection by body. A body, shape, or joint pick resolves to a body. A shape pick is
    // framed tighter in FocusBounds, so this is its fallback. Null when nothing resolves.
    public override b3BodyId FocusBody()
    {
        if (m_selKind == SelectionKind.SelBody || m_selKind == SelectionKind.SelShape || m_selKind == SelectionKind.SelJoint)
        {
            b3BodyId body = SelectedBody();
            if (b3Body_IsValid(body))
            {
                return body;
            }
        }
        return b3_nullBodyId;
    }

    // Nothing selected: fit the recording, not the empty base world. Reuses the on-load framing so the
    // current up-axis view transform is applied.
    public override void FocusHome()
    {
        FrameRecording();
    }

    // Where the follow cam should sit this frame. A body, shape or joint selection tracks the body's
    // center of mass, the stable point to watch even while a shape spins about it. A query tracks the
    // center of its recorded bounds. False when the selection resolves to nothing at this frame, which
    // happens before a body spawns or on a frame that does not issue the pinned query.
    bool FollowTarget(out b3Pos position)
    {
        position = default;

        if (m_player == IntPtr.Zero)
        {
            return false;
        }

        if (m_selKind == SelectionKind.SelQuery)
        {
            int sel = ResolveSelectedQuery();
            if (sel < 0)
            {
                return false;
            }

            b3AABB aabb = b3RecPlayer_GetFrameQuery(m_player, sel).aabb;
            if (b3IsValidAABB(aabb) == false)
            {
                return false;
            }

            position = b3ToPos(b3AABB_Center(aabb));
            return true;
        }

        b3BodyId body = SelectedBody();
        if (m_selKind == SelectionKind.SelNone || b3Body_IsValid(body) == false)
        {
            return false;
        }

        position = b3Body_GetWorldCenter(body);
        return true;
    }

    // Ride the selection. Returns true when the eye moved, so the caller can relatch the draw origin.
    bool UpdateFollowCamera()
    {
        if (m_followSelection == false || FollowTarget(out b3Pos position) == false)
        {
            return false;
        }

        m_camera.SetTarget(position);
        return true;
    }

    // Transport row shared by the right panel and the Timeline tab. Play is green, Pause red in the C
    // (ImGuiCol_Button colors); the facade buttons take no style colors, so the labels tell them apart.
    void DrawTransport()
    {
        int frame = b3RecPlayer_GetFrame(m_player);

        if (UI.Button("|<"))
        {
            SeekTo(0);
        }
        UI.SameLine();
        if (UI.Button("<"))
        {
            SeekTo(frame - 1);
            m_context.pause = true;
        }
        UI.SameLine();
        if (m_context.pause)
        {
            if (UI.Button("Play "))
            {
                m_context.pause = false;
            }
        }
        else
        {
            if (UI.Button("Pause"))
            {
                m_context.pause = true;
            }
        }
        UI.SameLine();
        if (UI.Button(">"))
        {
            // Staged forward keeps the creation-pose park reachable and resumes it; a plain seek
            // always lands on a whole frame and would skip past the pre-step.
            if (m_subStepOnCreate)
            {
                AdvanceOne(true);
                m_frameAccumulator = 0.0f;
            }
            else
            {
                SeekTo(frame + 1);
            }
            m_context.pause = true;
        }
        UI.SameLine();
        if (UI.Button(">|"))
        {
            SeekTo(m_info.frameCount);
        }
    }

    // Right info panel: a compact summary. The scene tree lives in the Outline window and the
    // transport in the Timeline tab.
    public override bool DrawControls()
    {
        if (m_player == IntPtr.Zero)
        {
            UI.TextWrapped("%s", m_status);
            return false;
        }

        if (UI.Button("Show Timeline"))
        {
            m_context.showMetrics = true;
            m_selectTimelineTab = true;
        }

        // Overlay every recorded query, not just the one selected in the outline.
        UI.Checkbox("Draw All Queries", ref m_drawAllQueries);

        // Keep the selection centered as the recording plays. Orbit and zoom still aim the view, and the
        // cursor is untouched, so picking and the scene tree keep working while it follows. The
        // silhouette outline drops while following, since a centered body needs no pointing at.
        UI.Checkbox("Follow Selection", ref m_followSelection);

        // View-only stand-up for recordings authored with +Z as up. The simulation is untouched.
        // Reframe on a toggle so the rotated bounds stay centered, matching the fit done on load.
        if (UI.Checkbox("Z-up View", ref m_context.viewZUp))
        {
            FrameRecording();
        }

        if (b3RecPlayer_HasDiverged(m_player))
        {
            UI.TextColored(b3_colorRed, "****DIVERGED****");
        }

        string phaseTag = b3RecPlayer_IsAtEnd(m_player) ? "  (end)"
                          : b3RecPlayer_IsAtPreStep(m_player) ? "  (pre-step)"
                                                              : "";
        UI.TextDisabled("Frame %d / %d%s", b3RecPlayer_GetFrame(m_player), m_info.frameCount, phaseTag);

        // Selection detail lives here in the info panel, not the Outline window, so the scene tree gets
        // the full left column. The child takes the remaining panel height and scrolls a long detail.
        // Return false so the panel adds no trailing separator below this full-height child.
        UI.Separator();
        UI.TextColored(b3_colorGoldenRod, "Detail");
        UI.BeginChild("DetailPane", 0.0f, 0.0f);
        DrawDetail();
        UI.EndChild();
        return false;
    }

    // Selection resolution. The selection is stored as creation ordinals so it survives a backward
    // seek that rebuilds the world. Each frame the ordinal maps back to a live id, or to null when
    // that object does not exist at the current frame.
    b3BodyId SelectedBody()
    {
        if (m_player == IntPtr.Zero || m_selBodyOrdinal < 0)
        {
            return b3_nullBodyId;
        }
        return b3RecPlayer_GetBodyId(m_player, m_selBodyOrdinal);
    }

    // Every shape on a body, sized to the real count so a body with many shapes still
    // selects. The slot model breaks under a fixed cap once the count exceeds it.
    void BodyShapes(b3BodyId bodyId)
    {
        int count = b3Body_GetShapeCount(bodyId);
        if (m_shapeBuffer.Length < count)
        {
            m_shapeBuffer = new b3ShapeId[count];
        }
        m_shapeCount = count;
        if (count > 0)
        {
            fixed (b3ShapeId* buffer = m_shapeBuffer)
            {
                b3Body_GetShapes(bodyId, buffer, count);
            }
        }
    }

    b3ShapeId SelectedShape()
    {
        b3BodyId body = SelectedBody();
        if (m_selKind != SelectionKind.SelShape || b3Body_IsValid(body) == false)
        {
            return b3_nullShapeId;
        }
        BodyShapes(body);
        return (m_selSlot >= 0 && m_selSlot < m_shapeCount) ? m_shapeBuffer[m_selSlot] : b3_nullShapeId;
    }

    b3JointId SelectedJoint()
    {
        b3BodyId body = SelectedBody();
        if (m_selKind != SelectionKind.SelJoint || b3Body_IsValid(body) == false)
        {
            return b3_nullJointId;
        }
        b3JointId* joints = stackalloc b3JointId[16];
        int n = b3Body_GetJoints(body, joints, 16);
        return (m_selSlot >= 0 && m_selSlot < n) ? joints[m_selSlot] : b3_nullJointId;
    }

    // Map the pinned query to this frame's flat query index, or -1 when the frame did not issue it. A
    // tagged query is matched by its caller id and instance, which track the logical query across steps
    // and seeks regardless of call order. An untagged query falls back to the per-kind call position.
    int ResolveSelectedQuery()
    {
        if (m_player == IntPtr.Zero || m_selKind != SelectionKind.SelQuery)
        {
            return -1;
        }
        int n = b3RecPlayer_GetFrameQueryCount(m_player);
        if (m_selQueryKey != 0)
        {
            int instance = 0;
            for (int i = 0; i < n; ++i)
            {
                if (b3RecPlayer_GetFrameQuery(m_player, i).key == m_selQueryKey)
                {
                    if (instance == m_selQueryInstance)
                    {
                        return i;
                    }
                    instance += 1;
                }
            }
            return -1;
        }
        if (m_selQueryKindOrdinal < 0)
        {
            return -1;
        }
        int ord = 0;
        for (int i = 0; i < n; ++i)
        {
            if (b3RecPlayer_GetFrameQuery(m_player, i).type == m_selQueryKind && ord++ == m_selQueryKindOrdinal)
            {
                return i;
            }
        }
        return -1;
    }

    int FindBodyOrdinal(b3BodyId body)
    {
        int count = b3RecPlayer_GetBodyCount(m_player);
        for (int i = 0; i < count; ++i)
        {
            if (B3_ID_EQUALS(b3RecPlayer_GetBodyId(m_player, i), body))
            {
                return i;
            }
        }
        return -1;
    }

    // Map a picked shape back to its body ordinal and shape slot. A null shape clears the selection.
    void SelectShape(b3ShapeId shape)
    {
        if (B3_IS_NULL(shape))
        {
            m_selKind = SelectionKind.SelNone;
            return;
        }
        b3BodyId body = b3Shape_GetBody(shape);
        int ordinal = FindBodyOrdinal(body);
        if (ordinal < 0)
        {
            m_selKind = SelectionKind.SelNone;
            return;
        }
        BodyShapes(body);
        int slot = -1;
        for (int i = 0; i < m_shapeCount; ++i)
        {
            if (B3_ID_EQUALS(m_shapeBuffer[i], shape))
            {
                slot = i;
                break;
            }
        }
        m_selKind = SelectionKind.SelShape;
        m_selBodyOrdinal = ordinal;
        m_selSlot = slot;
        m_revealSelection = true; // expand and scroll the tree to the picked shape next draw
    }

    // World-space overlay: a body's live contact points and normals, the most useful solver readout.
    // (Unused in the C as well; kept with the viewer.)
    void DrawBodyContacts(b3BodyId body)
    {
        b3ContactData* contacts = stackalloc b3ContactData[32];
        int capacity = b3Body_GetContactCapacity(body);
        if (capacity > 32)
        {
            capacity = 32;
        }
        int count = b3Body_GetContactData(body, contacts, capacity);
        for (int i = 0; i < count; ++i)
        {
            b3Pos originA = b3Body_GetWorldCenter(b3Shape_GetBody(contacts[i].shapeIdA));
            for (int m = 0; m < contacts[i].manifoldCount; ++m)
            {
                b3Manifold* manifold = contacts[i].manifolds + m;
                for (int p = 0; p < manifold->pointCount; ++p)
                {
                    b3Pos point = b3OffsetPos(originA, manifold->points[p].anchorA);
                    DrawPoint(point, 6.0f, MakeColor(b3_colorOrange));
                    DrawLine(point, b3OffsetPos(point, b3MulSV(0.3f, manifold->normal)), MakeColor(b3_colorOrange));
                }
            }
        }
    }

    // Left-edge Outline window plus the keyframe-policy popup. The selection detail lives in the right
    // info panel (DrawControls), so the tree owns the whole column.
    public override void DrawSampleWindows()
    {
        DrawLoadPopup();

        if (m_player == IntPtr.Zero || m_generating)
        {
            return;
        }

        // Logical px like the facade. 22 em in the C, capped so the 3D view and the info panel keep a phone screen.
        float fontSize = UI.GetFontSize();
        float panelWidth = MathF.Min(22.0f * fontSize, 0.4f * Shell.LogicalWidth);
        float menuBarHeight = UI.GetFrameHeight();
        float top = menuBarHeight + 0.5f * fontSize;

        // Stop above the metrics drawer when it is open so the panels do not overlap. The drawer height
        // mirrors the Shell's metrics drawer (16 em in the C).
        float drawerHeight = MathF.Min(MetricsDrawer.Height, 0.45f * Shell.LogicalHeight);
        float bottom = m_context.showMetrics ? (Shell.LogicalHeight - drawerHeight - fontSize)
                                             : (Shell.LogicalHeight - 0.5f * fontSize);

        UI.SetNextWindowPos(0.5f * fontSize, top);
        UI.SetNextWindowSize(panelWidth, bottom - top);
        // The Shell's window title shows "Outline" (the C draws it as GoldenRod text in a title-less window).
        UI.Begin("Outline");

        UI.BeginChild("OutlineTree", 0.0f, 0.0f);
        DrawOutlineTree();
        UI.EndChild();

        UI.End();
    }

    // Facade TreeNodeEx for a branch node, ImGui semantics: returns the open state and needs TreePop only when open.
    // The facade pushes a closed branch too, so pop it here. A node rebuilt by the facade (its label or an earlier
    // control changed) takes its default open state, so the last open state is passed as the default, which keeps
    // the user's expand/collapse the way ImGui's per-id storage does.
    static bool TreeBranch(string label, int flags, ref bool openState)
    {
        if (openState)
        {
            flags |= UI.TreeNodeFlags_DefaultOpen;
        }
        bool open = UI.TreeNodeEx(label, flags);
        if (open == false)
        {
            UI.TreePop();
        }
        openState = open;
        return open;
    }

    // Facade CollapsingHeader that keeps its open state across rebuilds (see TreeBranch).
    static bool Header(string label, ref bool openState)
    {
        openState = UI.CollapsingHeader(label, openState);
        return openState;
    }

    // Scan the whole recording once to index every recorded query. Drives the player frame 0 to end,
    // then seeks back to where the user was so the live view is undisturbed. One full replay pass, so
    // build lazily and cache. The scan replays the same deterministic path as playback, so it must not
    // trip the divergence flag on a clean recording.
    void BuildQueryIndex()
    {
        m_queryIndex.Clear();
        m_queryIndexBuilt = true;
        if (m_player == IntPtr.Zero)
        {
            return;
        }

        int resume = b3RecPlayer_GetFrame(m_player);
        b3RecPlayer_SeekFrame(m_player, 0);
        int* kindOrdinal = stackalloc int[ReplayQueryTypeCount];
        while (b3RecPlayer_IsAtEnd(m_player) == false)
        {
            b3RecPlayer_StepFrame(m_player);
            int frame = b3RecPlayer_GetFrame(m_player);
            int qn = b3RecPlayer_GetFrameQueryCount(m_player);
            for (int k = 0; k < ReplayQueryTypeCount; ++k)
            {
                kindOrdinal[k] = 0;
            }
            // Running occurrence count per key, so disambiguating same-key calls stays linear in the frame.
            m_keyInstance.Clear();
            for (int i = 0; i < qn; ++i)
            {
                b3RecQueryInfo q = b3RecPlayer_GetFrameQuery(m_player, i);
                QueryIndexRow row;
                row.frame = frame;
                row.type = q.type;
                row.kindOrdinal = kindOrdinal[(int)q.type]++;
                row.instance = q.key != 0 ? NextKeyInstance(q.key) : 0;
                row.key = q.key;
                row.id = q.id;
                row.name = q.name;
                row.filter = q.filter;
                row.origin = q.origin;
                row.hitCount = q.hitCount;

                // The label (name + id) is searchable, so typing a label or an entity id narrows results.
                string baseLabel = FormatQueryLabel(row.name, row.id, row.type, row.kindOrdinal);
                row.text = CFormat.Format("f%-5d %s  (%d)  cat 0x%llx", row.frame, baseLabel, row.hitCount,
                                          row.filter.categoryBits);
                // Hold the full text plus the ###qr id so a long label cannot truncate the id and collide rows.
                row.label = CFormat.Format("%s###qr%d", row.text, m_queryIndex.Count);
                m_queryIndex.Add(row);
            }
        }

        b3RecPlayer_SeekFrame(m_player, resume);
        m_replayWorldId = b3RecPlayer_GetWorldId(m_player);
    }

    // keyInstance[key]++ of the C (std::unordered_map default-inserts 0).
    int NextKeyInstance(ulong key)
    {
        m_keyInstance.TryGetValue(key, out int instance);
        m_keyInstance[key] = instance + 1;
        return instance;
    }

    static readonly string[] s_kindNames =
    {
        "any kind",   "overlap AABB",     "overlap shape", "cast ray",
        "cast shape", "cast ray closest", "cast mover",    "collide mover",
    };

    // Search box over the whole-recording query index, drawn above the scene tree. The index is built
    // lazily on first open, then cached until the recording changes. A result jumps to its frame and
    // pins the query, so stepping from there tracks it.
    void DrawQuerySearch()
    {
        // C: CollapsingHeader. The facade's CollapsingHeader hides everything after it until the next header when
        // closed, which would hide the scene tree, so this is a scoped branch node (same look).
        if (TreeBranch("Query Search", UI.TreeNodeFlags_None, ref m_openQuerySearch) == false)
        {
            return;
        }

        if (m_queryIndexBuilt == false)
        {
            BuildQueryIndex();
        }

        float fontSize = UI.GetFontSize();
        UI.PushItemWidth(-1.0f);
        UI.InputTextWithHint("##qsearch", "Filter by kind, frame, or category...", ref m_querySearch);
        UI.PopItemWidth();

        // Kind 0 is any, otherwise a specific b3RecQueryType in enum order.
        UI.PushItemWidth(8.0f * fontSize);
        UI.Combo("Kind", ref m_querySearchKind, s_kindNames, ReplayQueryTypeCount + 1);
        UI.PopItemWidth();
        UI.SameLine();
        UI.PushItemWidth(4.0f * fontSize);
        UI.InputInt("Min hits", ref m_querySearchMinHits, 0, 0);
        UI.PopItemWidth();
        if (m_querySearchMinHits < 0)
        {
            m_querySearchMinHits = 0;
        }

        if (UI.SmallButton("Rebuild"))
        {
            BuildQueryIndex();
        }
        UI.SameLine();
        UI.TextDisabled("%d recorded", m_queryIndex.Count);

        // C: an 11 em bordered child that scrolls; the facade flows the rows into the (scrolling) Outline window.
        UI.BeginChild("##qresults", 0.0f, 11.0f * fontSize);
        int shown = 0;
        for (int r = 0; r < m_queryIndex.Count; ++r)
        {
            QueryIndexRow row = m_queryIndex[r];
            if (m_querySearchKind != 0 && (int)row.type != m_querySearchKind - 1)
            {
                continue;
            }
            if (row.hitCount < m_querySearchMinHits)
            {
                continue;
            }

            if (ContainsNoCase(row.text, m_querySearch) == false)
            {
                continue;
            }

            UI.PushStyleColor(QueryKindColor(row.type));
            bool clicked = UI.Selectable(row.label, false);
            UI.PopStyleColor();
            if (clicked)
            {
                SeekTo(row.frame);
                m_context.pause = true;
                m_selKind = SelectionKind.SelQuery;
                m_selQueryKey = row.key;
                m_selQueryLabel = FormatQueryLabel(row.name, row.id, row.type, row.kindOrdinal);
                m_selQueryKind = row.type;
                m_selQueryKindOrdinal = row.kindOrdinal;
                m_selQueryInstance = row.instance;
                m_selQuery = ResolveSelectedQuery();
                m_revealSelection = true; // expand and scroll the Queries node to the pinned row
            }
            shown++;
        }
        if (shown == 0)
        {
            UI.TextDisabled("No matching queries.");
        }
        UI.EndChild();
        UI.Separator();

        UI.TreePop();
    }

    // Recorded scene tree: bodies by creation ordinal, expandable to their shapes and joints.
    // Destroyed bodies keep their ordinal but are not shown, so a stored selection stays put.
    void DrawOutlineTree()
    {
        // Cleared each draw, set again if the cursor lands on a query row this frame.
        m_hoverQuery = -1;

        // Whole-recording query search sits above the scene tree. A jump from there can set the reveal
        // flag, so draw it before capturing reveal below.
        DrawQuerySearch();

        // A viewport pick or a search jump asks the tree to reveal its target once: expand the owner and
        // scroll to the row. Consumed at the end so it never fights the user's own expand/collapse.
        bool reveal = m_revealSelection;

        b3JointId* joints = stackalloc b3JointId[16];
        int count = b3RecPlayer_GetBodyCount(m_player);
        while (m_bodyOpen.Count < count)
        {
            m_bodyOpen.Add(false);
        }
        for (int ord = 0; ord < count; ++ord)
        {
            b3BodyId bodyId = b3RecPlayer_GetBodyId(m_player, ord);
            if (B3_IS_NULL(bodyId) || b3Body_IsValid(bodyId) == false)
            {
                continue;
            }

            bool ownsSelection = m_selBodyOrdinal == ord &&
                                 (m_selKind == SelectionKind.SelBody || m_selKind == SelectionKind.SelShape || m_selKind == SelectionKind.SelJoint);

            string bodyName = b3Body_GetName(bodyId);
            if (string.IsNullOrEmpty(bodyName))
            {
                b3BodyType bodyType = b3Body_GetType(bodyId);
                bodyName = ReplayBodyTypeName(bodyType);
            }

            string label = CFormat.Format("Body %d  %s###b%d", ord, bodyName, ord);

            int flags = UI.TreeNodeFlags_OpenOnArrow | UI.TreeNodeFlags_SpanAvailWidth;
            if (m_selKind == SelectionKind.SelBody && m_selBodyOrdinal == ord)
            {
                flags |= UI.TreeNodeFlags_Selected;
            }
            // Reveal a picked shape or joint by expanding its body.
            if (reveal && ownsSelection && m_selKind != SelectionKind.SelBody)
            {
                UI.SetNextItemOpen(true);
            }
            bool bodyOpen = m_bodyOpen[ord];
            bool open = TreeBranch(label, flags, ref bodyOpen);
            m_bodyOpen[ord] = bodyOpen;
            // C: ImGui::SetScrollHereY(0.5f) on reveal of a body selection; the facade has no scroll-to-item.
            // C selects on a label click and toggles on the arrow (IsItemToggledOpen). The facade header has no arrow
            // region, so a click both toggles and selects.
            if (UI.IsItemClicked())
            {
                m_selKind = SelectionKind.SelBody;
                m_selBodyOrdinal = ord;
                m_selSlot = -1;
            }
            if (open == false)
            {
                continue;
            }

            BodyShapes(bodyId);
            for (int s = 0; s < m_shapeCount; ++s)
            {
                string shapeName = b3Shape_GetName(m_shapeBuffer[s]);
                if (string.IsNullOrEmpty(shapeName))
                {
                    b3ShapeType shapeType = b3Shape_GetType(m_shapeBuffer[s]);
                    shapeName = ReplayShapeTypeName(shapeType);
                }
                string sl = CFormat.Format("Shape %d  %s###b%ds%d", s, shapeName, ord, s);
                int lf = UI.TreeNodeFlags_Leaf | UI.TreeNodeFlags_SpanAvailWidth | UI.TreeNodeFlags_NoTreePushOnOpen;
                if (m_selKind == SelectionKind.SelShape && m_selBodyOrdinal == ord && m_selSlot == s)
                {
                    lf |= UI.TreeNodeFlags_Selected;
                }
                UI.TreeNodeEx(sl, lf);
                if (UI.IsItemClicked())
                {
                    m_selKind = SelectionKind.SelShape;
                    m_selBodyOrdinal = ord;
                    m_selSlot = s;
                }
            }

            int jn = b3Body_GetJoints(bodyId, joints, 16);
            for (int j = 0; j < jn; ++j)
            {
                string jl = CFormat.Format("%s joint###b%dj%d", ReplayJointTypeName(b3Joint_GetType(joints[j])), ord, j);
                int lf = UI.TreeNodeFlags_Leaf | UI.TreeNodeFlags_SpanAvailWidth | UI.TreeNodeFlags_NoTreePushOnOpen;
                if (m_selKind == SelectionKind.SelJoint && m_selBodyOrdinal == ord && m_selSlot == j)
                {
                    lf |= UI.TreeNodeFlags_Selected;
                }
                UI.TreeNodeEx(jl, lf);
                if (UI.IsItemClicked())
                {
                    m_selKind = SelectionKind.SelJoint;
                    m_selBodyOrdinal = ord;
                    m_selSlot = j;
                }
            }

            UI.TreePop();
        }

        // Spatial queries recorded for the current frame. A row is colored by kind and numbered within
        // its kind, so the Nth ray cast keeps the same label every frame the app issues it. Selecting one
        // pins that kind and ordinal, and the overlay and detail then track it as the recording steps.
        int qn = b3RecPlayer_GetFrameQueryCount(m_player);
        string ql = CFormat.Format("Queries (%d)###queries", qn);
        if (reveal && m_selKind == SelectionKind.SelQuery)
        {
            UI.SetNextItemOpen(true);
        }
        if (TreeBranch(ql, UI.TreeNodeFlags_SpanAvailWidth, ref m_openQueries))
        {
            int* kindOrdinal = stackalloc int[ReplayQueryTypeCount];
            for (int k = 0; k < ReplayQueryTypeCount; ++k)
            {
                kindOrdinal[k] = 0;
            }
            // Count earlier same-key queries as we go so a tag issued several times this frame (the mover
            // slide loop) gets a stable instance number. Untagged queries have no shared identity.
            m_keyInstance.Clear();
            for (int i = 0; i < qn; ++i)
            {
                b3RecQueryInfo q = b3RecPlayer_GetFrameQuery(m_player, i);
                int ord = kindOrdinal[(int)q.type]++;
                int instance = q.key != 0 ? NextKeyInstance(q.key) : 0;
                string? qname = q.name;
                string baseLabel = FormatQueryLabel(qname, q.id, q.type, ord);
                string qi = CFormat.Format("%s  (%d)###q%d", baseLabel, q.hitCount, i);
                int lf = UI.TreeNodeFlags_Leaf | UI.TreeNodeFlags_SpanAvailWidth | UI.TreeNodeFlags_NoTreePushOnOpen;
                bool pinned = m_selKind == SelectionKind.SelQuery &&
                              (m_selQueryKey != 0 ? (q.key == m_selQueryKey && instance == m_selQueryInstance)
                                                  : (q.type == m_selQueryKind && ord == m_selQueryKindOrdinal));
                if (pinned)
                {
                    lf |= UI.TreeNodeFlags_Selected;
                }
                UI.PushStyleColor(QueryKindColor(q.type));
                UI.TreeNodeEx(qi, lf);
                UI.PopStyleColor();
                // C: ImGui::SetScrollHereY(0.5f) on reveal of the pinned row; the facade has no scroll-to-item.
                if (UI.IsItemHovered())
                {
                    m_hoverQuery = i;
                }
                if (UI.IsItemClicked())
                {
                    m_selKind = SelectionKind.SelQuery;
                    m_selQueryKey = q.key;
                    m_selQueryLabel = FormatQueryLabel(qname, q.id, q.type, ord);
                    m_selQueryKind = q.type;
                    m_selQueryKindOrdinal = ord;
                    m_selQueryInstance = instance;
                    m_selQuery = i;
                }
            }
            UI.TreePop();
        }

        m_revealSelection = false;
    }

    // Detail pane for the current selection, resolved to live ids each frame. With nothing selected,
    // show the world summary.
    void DrawDetail()
    {
        if (m_selKind == SelectionKind.SelNone)
        {
            UI.TextWrapped("Click a node, or a shape in the view.");
            if (B3_IS_NON_NULL(m_replayWorldId))
            {
                b3Vec3 g = b3World_GetGravity(m_replayWorldId);
                b3Counters c = b3World_GetCounters(m_replayWorldId);
                UI.Text("gravity (%.2f, %.2f, %.2f)", g.x, g.y, g.z);
                UI.Text("bodies %d  shapes %d", c.bodyCount, c.shapeCount);
                UI.Text("contacts %d  joints %d", c.contactCount, c.jointCount);
            }
            return;
        }

        if (m_selKind == SelectionKind.SelQuery)
        {
            DrawQueryDetail();
            return;
        }

        b3BodyId body = SelectedBody();
        if (b3Body_IsValid(body) == false)
        {
            UI.TextDisabled("Not present at this frame.");
            return;
        }

        DrawBodyDetail(body);
        if (m_selKind == SelectionKind.SelShape)
        {
            b3ShapeId shape = SelectedShape();
            if (b3Shape_IsValid(shape))
            {
                DrawShapeDetail(shape);
            }
        }
        else if (m_selKind == SelectionKind.SelJoint)
        {
            b3JointId joint = SelectedJoint();
            if (b3Joint_IsValid(joint))
            {
                DrawJointDetail(joint);
            }
        }
        DrawContactDetail(body);
    }

    void DrawBodyDetail(b3BodyId body)
    {
        if (Header("Body", ref m_openBody) == false)
        {
            return;
        }

        string name = b3Body_GetName(body);
        b3WorldTransform xf = b3Body_GetTransform(body);
        b3Vec3 v = b3Body_GetLinearVelocity(body);
        b3Vec3 w = b3Body_GetAngularVelocity(body);
        b3GetAxisAngle(out float spin, xf.q);

        UI.Text("id      %d", body.index1);
        UI.Text("name    %s", string.IsNullOrEmpty(name) == false ? name : "(none)");
        UI.Text("type    %s", ReplayBodyTypeName(b3Body_GetType(body)));
        UI.Text("pos     (%.3f, %.3f, %.3f)", xf.p.x, xf.p.y, xf.p.z);
        UI.Text("spin    %.1f deg", spin * B3_RAD_TO_DEG);
        UI.Text("vel     (%.3f, %.3f, %.3f)", v.x, v.y, v.z);
        UI.Text("omega   (%.3f, %.3f, %.3f)", w.x, w.y, w.z);
        UI.Text("speed   %.3f  spin rate %.3f", b3Length(v), b3Length(w));
        UI.Text("mass    %.4g kg", b3Body_GetMass(body));
        UI.Text("awake   %s", b3Body_IsAwake(body) ? "yes" : "no");
        UI.Text("enabled %s", b3Body_IsEnabled(body) ? "yes" : "no");
        UI.Text("bullet  %s", b3Body_IsBullet(body) ? "yes" : "no");
        UI.Text("gravity scale %.2f", b3Body_GetGravityScale(body));
        UI.Text("shapes %d  joints %d", b3Body_GetShapeCount(body), b3Body_GetJointCount(body));
    }

    void DrawShapeDetail(b3ShapeId shape)
    {
        if (Header("Shape", ref m_openShape) == false)
        {
            return;
        }

        UI.Text("id      %d", shape.index1);
        UI.Text("type     %s", ReplayShapeTypeName(b3Shape_GetType(shape)));
        b3Filter f = b3Shape_GetFilter(shape);
        UI.Text("category 0x%016llx", f.categoryBits);
        UI.Text("mask     0x%016llx", f.maskBits);
        UI.Text("group    %d", f.groupIndex);
        UI.Text("density  %.3g", b3Shape_GetDensity(shape));
        UI.Text("friction %.3g", b3Shape_GetFriction(shape));
        UI.Text("restitution %.3g", b3Shape_GetRestitution(shape));
        UI.Text("sensor   %s", b3Shape_IsSensor(shape) ? "yes" : "no");
        b3SurfaceMaterial mat = b3Shape_GetSurfaceMaterial(shape);
        UI.Text("custom color 0x%06x", mat.customColor);
        b3AABB aabb = b3Shape_GetAABB(shape);
        UI.Text("aabb (%.2f, %.2f, %.2f)", aabb.lowerBound.x, aabb.lowerBound.y, aabb.lowerBound.z);
        UI.Text("     (%.2f, %.2f, %.2f)", aabb.upperBound.x, aabb.upperBound.y, aabb.upperBound.z);

        if (b3Shape_GetType(shape) == b3_compoundShape)
        {
            b3CompoundData* compound = b3Shape_GetCompound(shape);
            int childCount = compound->capsuleCount + compound->hullCount + compound->meshCount + compound->sphereCount;
            UI.Text("children %d", childCount);
            UI.Text("  capsules %d", compound->capsuleCount);
            UI.Text("  hulls    %d (%d unique)", compound->hullCount, compound->sharedHullCount);
            UI.Text("  meshes   %d (%d unique)", compound->meshCount, compound->sharedMeshCount);
            UI.Text("  spheres  %d", compound->sphereCount);
            UI.Text("materials %d", compound->materialCount);
            UI.Text("tree height %d  nodes %d", compound->treeHeight, compound->nodeCount);
            UI.Text("bytes %d", compound->byteCount);
        }
    }

    void DrawContactDetail(b3BodyId body)
    {
        b3ContactData* contacts = stackalloc b3ContactData[32];
        int capacity = b3Body_GetContactCapacity(body);
        if (capacity > 32)
        {
            capacity = 32;
        }
        int count = b3Body_GetContactData(body, contacts, capacity);

        string header = CFormat.Format("Contacts (%d)###contacts", count);
        if (Header(header, ref m_openContacts) == false)
        {
            return;
        }

        for (int i = 0; i < count; ++i)
        {
            UI.Text("shapes %d / %d", contacts[i].shapeIdA.index1, contacts[i].shapeIdB.index1);
            for (int m = 0; m < contacts[i].manifoldCount; ++m)
            {
                b3Manifold* manifold = contacts[i].manifolds + m;
                UI.Text("normal (%.2f, %.2f, %.2f)", manifold->normal.x, manifold->normal.y, manifold->normal.z);
                UI.Text("points %d", manifold->pointCount);
                for (int p = 0; p < manifold->pointCount; ++p)
                {
                    ref b3ManifoldPoint mp = ref manifold->points[p];
                    UI.Text("  sep %.3f  Pn %.2g", mp.separation, mp.normalImpulse);
                }
            }

            UI.Separator();
        }
    }

    void DrawJointDetail(b3JointId joint)
    {
        if (Header("Joint", ref m_openJoint) == false)
        {
            return;
        }

        b3JointType type = b3Joint_GetType(joint);
        UI.Text("type     %s", ReplayJointTypeName(type));
        UI.Text("body A   %d", b3Joint_GetBodyA(joint).index1);
        UI.Text("body B   %d", b3Joint_GetBodyB(joint).index1);
        UI.Text("collide  %s", b3Joint_GetCollideConnected(joint) ? "yes" : "no");
        UI.Text("force    %.3g", b3Length(b3Joint_GetConstraintForce(joint)));
        UI.Text("torque   %.3g", b3Length(b3Joint_GetConstraintTorque(joint)));

        switch (type)
        {
            case b3_revoluteJoint:
                UI.Text("angle    %.1f deg", b3RevoluteJoint_GetAngle(joint) * B3_RAD_TO_DEG);
                break;
            case b3_prismaticJoint:
                UI.Text("translation %.3f", b3PrismaticJoint_GetTranslation(joint));
                break;
            case b3_distanceJoint:
                UI.Text("length   %.3f", b3DistanceJoint_GetCurrentLength(joint));
                break;
            default:
                break;
        }
    }

    // Detail for the pinned recorded query: type, filter, origin, sweep, and the recorded hit shapes.
    // The pin is a kind plus per-kind ordinal, so re-resolve it to this frame; absent means the frame
    // did not issue it, while the pin stays put and repopulates when the query returns.
    void DrawQueryDetail()
    {
        m_selQuery = ResolveSelectedQuery();
        if (m_selQuery < 0)
        {
            UI.PushStyleColor(QueryKindColor(m_selQueryKind));
            UI.TextUnformatted(m_selQueryLabel.Length != 0 ? m_selQueryLabel : "query");
            UI.PopStyleColor();
            UI.TextDisabled("Not present at this frame.");
            return;
        }

        b3RecQueryInfo q = b3RecPlayer_GetFrameQuery(m_player, m_selQuery);
        if (Header("Query", ref m_openQuery) == false)
        {
            return;
        }

        string? qname = q.name;
        if (qname != null)
        {
            UI.Text("label    %s", qname);
        }
        if (q.id != 0)
        {
            UI.Text("id       %llu", q.id);
        }
        if (q.key != 0)
        {
            UI.Text("type     %s", ReplayQueryTypeName(q.type));
        }
        else
        {
            UI.Text("type     %s #%d", ReplayQueryTypeName(q.type), m_selQueryKindOrdinal);
        }
        UI.Text("category 0x%016llx", q.filter.categoryBits);
        UI.Text("mask     0x%016llx", q.filter.maskBits);
        if (q.type != b3RecQueryType.b3_recQueryOverlapAABB)
        {
            UI.Text("origin   (%.2f, %.2f, %.2f)", q.origin.x, q.origin.y, q.origin.z);
        }
        // Translation is the ray or sweep vector. Overlaps and collide-mover leave it zero.
        if (q.type == b3RecQueryType.b3_recQueryCastRay || q.type == b3RecQueryType.b3_recQueryCastRayClosest ||
            q.type == b3RecQueryType.b3_recQueryCastShape || q.type == b3RecQueryType.b3_recQueryCastMover)
        {
            UI.Text("sweep    (%.2f, %.2f, %.2f)", q.translation.x, q.translation.y, q.translation.z);
        }
        UI.Text("hits     %d", q.hitCount);

        // Hit shape ids as one wrapped list so a many-hit query stays compact.
        const int lineCapacity = 256;
        m_hitLine.Clear();
        for (int h = 0; h < q.hitCount && m_hitLine.Length < lineCapacity - 12; ++h)
        {
            b3RecQueryHit hit = b3RecPlayer_GetFrameQueryHit(m_player, m_selQuery, h);
            m_hitLine.Append(hit.shape.index1).Append(' ');
        }
        if (q.hitCount > 0)
        {
            UI.TextWrapped("hit shapes: %s", m_hitLine.ToString());
        }
    }

    static readonly string[] s_speedNames = { "0.25x", "0.5x", "1x", "2x", "4x" };
    static readonly float[] s_speedValues = { 0.25f, 0.5f, 1.0f, 2.0f, 4.0f };

    // Timeline tab in the metrics drawer: file, transport, keyframe readout, scrubber, divergence.
    public override void DrawMetricsTab()
    {
        // C: ImGuiTabItemFlags_SetSelected while set. The facade cannot select a drawer tab, so the request is
        // only consumed; the user picks the Timeline tab in the drawer.
        if (m_selectTimelineTab)
        {
            m_selectTimelineTab = false;
        }
        if (UI.BeginTabItem("Timeline") == false)
        {
            return;
        }

        // File row, always available so a recording can be loaded even when none is open.
        UI.Text("File: %s  %s", m_path, m_status);

        if (m_player == IntPtr.Zero)
        {
            UI.EndTabItem();
            return;
        }

        float fontSize = UI.GetFontSize();

        // Transport row: buttons, speed, loop, replay worker count.
        DrawTransport();

        UI.SameLine();
        int speedIndex = 2;
        for (int i = 0; i < 5; ++i)
        {
            if (m_speed == s_speedValues[i])
            {
                speedIndex = i;
            }
        }
        UI.PushItemWidth(5.0f * fontSize);
        if (UI.Combo("Speed", ref speedIndex, s_speedNames, 5))
        {
            m_speed = s_speedValues[speedIndex];
        }
        UI.PopItemWidth();
        UI.SameLine();
        UI.Checkbox("Loop", ref m_loop);
        UI.SameLine();

        // Single-step parks at a frame's pre-integration pose when it spawns bodies, so a new body
        // shows at its creation transform before the solver moves it. Forward single-step only.
        UI.Checkbox("Sub-step spawns", ref m_subStepOnCreate);

#if !WEB
        UI.SameLine();

        // Replaying at a different worker count re-partitions the constraint graph, a visual
        // cross-thread determinism check. The setter applies it without rebuilding the world.
        // (Not on the web: that library has no threads, like the Shell's Workers slider.)
        UI.PushItemWidth(6.0f * fontSize);
        if (UI.SliderInt("Workers", ref m_context.workerCount, 1, B3_MAX_WORKERS))
        {
            b3RecPlayer_SetWorkerCount(m_player, m_context.workerCount);
        }
        UI.PopItemWidth();
#endif

        double mb = (double)b3RecPlayer_GetKeyframeBytes(m_player) / (1024.0 * 1024.0);
        UI.TextDisabled("keyframe spacing %d frames, %.1f MB", b3RecPlayer_GetKeyframeInterval(m_player), mb);

        // Scrubber seeks both directions; backward uses the keyframe ring.
        int scrub = b3RecPlayer_GetFrame(m_player);
        UI.PushItemWidth(-FLT_MIN);
        if (UI.SliderInt("##frame", ref scrub, 0, m_info.frameCount))
        {
            SeekTo(scrub);
            m_context.pause = true;
        }
        UI.PopItemWidth();

        // Mark where the replay first diverged on the scrubber track. C: a red line drawn over the slider with
        // the window draw list; the facade has no draw list, so a bar under the scrubber fills up to that frame.
        int divergeFrame = b3RecPlayer_GetDivergeFrame(m_player);
        if (divergeFrame >= 0 && m_info.frameCount > 0)
        {
            float t = (float)divergeFrame / (float)m_info.frameCount;
            UI.ProgressBar(t, CFormat.Format("diverged at frame %d", divergeFrame));
        }

        float hz = m_info.timeStep > 0.0f ? 1.0f / m_info.timeStep : 0.0f;
        b3Counters c = b3World_GetCounters(m_replayWorldId);
        UI.Text("frames %d", m_info.frameCount);
        UI.SameLine();
        UI.Text("   %.0f Hz, %d sub-steps", hz, m_info.subStepCount);
        if (m_info.lengthScale > 0.0f)
        {
            UI.SameLine();
            UI.Text("   %g units/m", m_info.lengthScale);
        }
        UI.SameLine();
        UI.Text("   bodies %d  shapes %d  contacts %d  joints %d", c.bodyCount, c.shapeCount, c.contactCount, c.jointCount);

        if (divergeFrame >= 0)
        {
            UI.SameLine();
            UI.TextColored(b3_colorRed, "   diverged at frame %d", divergeFrame);
        }

        UI.EndTabItem();
    }

    // Left click selects a shape to inspect by its creation ordinal, so the selection survives a
    // backward seek that rebuilds the world. Picking only reads the world, it never creates the drag
    // joint the base sample does, so the replay is not mutated.
    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button != 0 || modifiers != 0 || B3_IS_NULL(m_replayWorldId))
        {
            return;
        }

        PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
        b3QueryFilter queryFilter = b3DefaultQueryFilter();
        b3RayResult result = b3World_CastRayClosest(m_replayWorldId, pickRay.origin, pickRay.translation, queryFilter);
        SelectShape(result.hit ? result.shapeId : b3_nullShapeId);
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
    }

    public override void MouseMove(b3Vec2 p)
    {
    }

    IntPtr m_player;             // b3RecPlayer*
    b3WorldId m_replayWorldId;   // player-owned world we draw and pick; separate from the empty base world
    b3RecPlayerInfo m_info;      // cached at load for the timeline readout and camera framing
    string m_path;
    string m_status;
    float m_speed;
    float m_frameAccumulator;
    bool m_loop;
    bool m_subStepOnCreate;      // single-step parks at a frame's pre-integration pose when it spawns bodies

    bool m_selectTimelineTab;    // one-shot: focus the Timeline tab on the next draw
    bool m_prevShowMetrics;      // restore the drawer state on exit
    bool m_prevViewZUp;          // restore the up-axis view on exit

    // Load popup state. A fresh open configures the keyframe policy here, then the popup switches to a
    // progress bar while every keyframe is generated up front. Temporaries hold the in-popup edits so
    // Cancel leaves the persisted settings untouched.
    bool m_requestLoadPopup;
    bool m_generating;
    int m_popupBudgetMB;
    int m_popupMinInterval;

    // Selection by creation ordinal so it survives a backward seek that rebuilds the world.
    SelectionKind m_selKind;
    int m_selBodyOrdinal;
    int m_selSlot;               // shape or joint slot within the selected body
    int m_selQuery;              // resolved query index for the current frame, recomputed from the pin below
    bool m_revealSelection;      // one-shot: expand and scroll the tree to a viewport pick or search jump
    bool m_drawAllQueries;       // overlay every recorded query, not just the selected one
    int m_hoverQuery;            // outline query row under the cursor, drawn as a transient highlight

    // Follow cam. Unlike the third person camera the character samples use, this drives the pivot only.
    // The cursor stays free, so picking, the timeline and the scene tree keep working and orbit still
    // aims the view.
    bool m_followSelection;

    // Re-usable buffer for getting all shapes from a body.
    b3ShapeId[] m_shapeBuffer = new b3ShapeId[16];
    int m_shapeCount;

    // A pinned query prefers its identity key (the hash of the caller id and label), the robust identity
    // that tracks the logical query regardless of call order. A tag issued several times per step (the
    // mover slide loop) shares one key across its calls, so the instance index tells those calls apart.
    // Untagged queries (key 0) fall back to the per-kind call position, stable only while queries keep
    // the same order each frame.
    ulong m_selQueryKey;
    string m_selQueryLabel;      // pinned query's display label, for the absent-frame readout
    b3RecQueryType m_selQueryKind;
    int m_selQueryKindOrdinal;
    int m_selQueryInstance;      // occurrence among same-key queries this frame, 0 unless a tag repeats

    readonly List<QueryIndexRow> m_queryIndex = new();
    bool m_queryIndexBuilt;
    string m_querySearch;
    int m_querySearchKind;       // 0 any, else b3RecQueryType + 1
    int m_querySearchMinHits;    // hide queries with fewer hits

    // C# port only: re-used scratch (no per-frame containers) and the open states the facade forgets on a rebuild.
    readonly Dictionary<ulong, int> m_keyInstance = new();
    readonly StringBuilder m_hitLine = new(256);
    readonly List<bool> m_bodyOpen = new();
    bool m_openQuerySearch;
    bool m_openQueries;
    bool m_openBody = true;      // ImGuiTreeNodeFlags_DefaultOpen in the C
    bool m_openShape = true;
    bool m_openJoint = true;
    bool m_openQuery = true;
    bool m_openContacts;
}

static class SampleReplayRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterReplay("Replay", "Viewer", c => new ReplayViewer(c));
    }
#pragma warning restore CA2255
}
