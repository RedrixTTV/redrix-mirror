using Vortice.Direct3D11;

namespace RedrixMirror;

/// <summary>
/// Common interface for a picture source that the <see cref="Renderer"/> mirrors, regardless
/// of HOW the picture is produced. Two implementations:
///   * <see cref="DuplicationCapture"/> - a whole monitor (DXGI Desktop Duplication).
///   * <see cref="WindowCapture"/>      - a single window / full-screen app
///                                        (Windows.Graphics.Capture, like OBS window capture).
///
/// The renderer consumes only this seam (an FP16 SRV plus size and cursor info); the whole
/// pipeline after it (tone map / layout / crop / present) is identical for both sources. New
/// source types can be plugged in without touching the renderer or the engine loop.
/// </summary>
public interface ICaptureSource : IDisposable
{
    /// <summary>Width/height of the current source in real pixels (monitor or window content).</summary>
    int Width { get; }
    int Height { get; }

    /// <summary>True when the source delivers HDR, so the tone map shader rolls the highlights.
    /// When false the picture is already SDR and is passed through 1:1 (no tone mapping).
    /// NOTE: this describes the VALUE RANGE, not the encoding: both sources deliver
    /// R16G16B16A16_FLOAT and therefore always LINEAR scRGB - in SDR mode too.</summary>
    bool InputIsHdr { get; }

    /// <summary>Re-read source-side state that can change while running - above all HDR on/off
    /// at the monitor. Called periodically and after every <see cref="Recover"/>, so that
    /// toggling HDR does not keep running with the wrong colour maths until the next render
    /// restart. Sources with no changeable state: no-op.</summary>
    void RefreshSourceState();

    /// <summary>
    /// True when the buffer behind <see cref="Srv"/> holds LINEAR light (FP16 scRGB), false
    /// when it is sRGB-ENCODED (an 8-bit desktop copy). This is about the encoding, where
    /// <see cref="InputIsHdr"/> is about the value range, and the two are independent: an
    /// 8-bit buffer is always SDR, but an FP16 buffer can be either.
    ///
    /// Getting it wrong is not subtle. Treating an sRGB buffer as linear leaves the picture
    /// far too bright; treating a linear one as sRGB applies a second gamma and it comes out
    /// far too dark.
    /// </summary>
    bool BufferIsLinear { get; }

    /// <summary>Shader-readable copy of the last frame. null = no frame yet.</summary>
    ID3D11ShaderResourceView? Srv { get; }

    // -- Mouse cursor (delivered separately by DXGI; only monitor capture uses this, window
    //    capture already bakes the cursor into the frame and so reports "not visible" here). ---
    bool CursorVisible { get; }
    int CursorX { get; }
    int CursorY { get; }
    int CursorW { get; }
    int CursorH { get; }
    ID3D11ShaderResourceView? CursorSrv { get; }

    /// <summary>
    /// Wait for a new frame from the source and copy it into the SRV. true = a new frame is in
    /// the SRV, false = nothing arrived within the timeout, or <paramref name="shouldCopy"/>
    /// declined this one. Throws on a real loss (e.g. ACCESS_LOST / source gone), and the
    /// render loop then decides between recovery (<see cref="Recover"/>) and a full reinit.
    ///
    /// This is the ONE call in the render loop that is allowed to block: the source's own
    /// frame clock is the loop's clock, and the thread should be asleep in here the rest of
    /// the time. An implementation that returns immediately when no frame is ready turns the
    /// loop into a busy poll that burns a core.
    /// </summary>
    /// <param name="shouldCopy">
    /// Asked once per arrived frame, AFTER the wait and BEFORE the copy, so a frame the pacer
    /// is going to drop costs no GPU copy at all. null = copy everything.
    /// </param>
    bool TryAcquire(ID3D11DeviceContext ctx, int timeoutMs = 16, Func<bool>? shouldCopy = null);

    /// <summary>Bring the source back after a loss without a full reinit (e.g. recreate the
    /// duplication or the frame pool). true = recovered, false = unrecoverable (the caller
    /// rebuilds the whole render chain). On false it leaves a clean state behind, so nothing
    /// spins on a half-dead resource.</summary>
    bool Recover();

    /// <summary>Apply live config (hot reload) to the source, as far as it has a source-side
    /// effect. Example: window capture switches the WGC session's cursor capture live. Sources
    /// without such state (monitor capture: the renderer draws the cursor) implement it as a no-op.</summary>
    void ApplyLiveConfig(MirrorConfig cfg);
}
