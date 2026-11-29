using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;
using SharpGen.Runtime;

namespace RedrixMirror;

/// <summary>
/// DXGI Desktop Duplication of one output. Delivers a shader-readable copy per frame
/// (R16G16B16A16_Float) as an SRV. HDR capable via DuplicateOutput1 with FP16.
///
/// The mouse cursor is NOT part of the desktop image (DXGI delivers it separately: position
/// plus shape). It is optionally read here and provided as a BGRA texture, so the renderer can
/// composite it on request (output.show_cursor).
/// </summary>
public sealed class DuplicationCapture : ICaptureSource
{
    private readonly ID3D11Device _device;
    private readonly IDXGIOutput6 _output;   // for Recover() - duplication is bound to the output
    private IDXGIOutputDuplication? _dup;
    private ID3D11Texture2D? _copyTex;
    private ID3D11ShaderResourceView? _srv;

    // Cursor
    private ID3D11Texture2D? _cursorTex;
    private ID3D11ShaderResourceView? _cursorSrv;
    private byte[]? _shapeBuf;
    private bool _drawCursor;   // show_cursor, followed live - decides whether a cursor-only
                                // wake-up is worth a redraw at all

    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool InputIsHdr { get; private set; }
    public ID3D11ShaderResourceView? Srv => _srv;

    public bool CursorVisible { get; private set; }
    public int CursorX { get; private set; }
    public int CursorY { get; private set; }
    public int CursorW { get; private set; }
    public int CursorH { get; private set; }
    public ID3D11ShaderResourceView? CursorSrv => _cursorSrv;

    // Which format the desktop is being duplicated into, and therefore how the shader has to
    // read it. Fixed for the life of the duplication: changing it means rebuilding, which the
    // engine does by ending the session.
    private readonly string _formatPref;
    private bool _fp16;

    public bool BufferIsLinear => _fp16;

    /// <summary>True when the current duplication format no longer suits the source's HDR
    /// state - the engine then rebuilds the session rather than showing the wrong picture.</summary>
    public bool FormatStale => _fp16 != WantFp16();

    public DuplicationCapture(ID3D11Device device, IDXGIOutput6 output, string formatPref = "auto")
    {
        _device = device;
        _output = output;
        _formatPref = formatPref;
        var desc = output.Description1;
        Width = desc.DesktopCoordinates.Right - desc.DesktopCoordinates.Left;
        Height = desc.DesktopCoordinates.Bottom - desc.DesktopCoordinates.Top;
        InputIsHdr = ReadHdrState();
        _dup = CreateDuplication();
    }

    /// <summary>FP16 only buys values above the white point, which only an HDR source has.</summary>
    /// <summary>
    /// FP16 is mandatory for an HDR source, not merely preferable. An 8-bit duplication of an
    /// HDR output is refused outright by DXGI on some drivers (E_INVALIDARG), and where it is
    /// accepted it hands back an SDR conversion that the HDR colour maths then mangles. So
    /// "rgba8" means "8-bit when the source can be carried by 8 bits", never "8-bit always".
    /// </summary>
    private bool WantFp16() => _formatPref == "fp16" || InputIsHdr;

    /// <summary>
    /// Duplicate at the cheapest format that can carry this source. B8G8R8A8_UNORM is what an
    /// SDR desktop already is, so the compositor hands it over with no conversion and at half
    /// the memory traffic of FP16.
    ///
    /// The 8-bit attempt is only made where it can succeed. A failed DuplicateOutput1 is not
    /// reliably free: DXGI permits one duplication per output per process, and a call that
    /// throws can leave the slot held, so the fallback attempt fails too and the whole session
    /// dies with an E_INVALIDARG that names neither cause. Asking only for what the source can
    /// actually provide avoids needing the fallback at all; it stays as a backstop, with the
    /// output released in between so the second attempt starts from a clean slot.
    /// </summary>
    private IDXGIOutputDuplication CreateDuplication()
    {
        _fp16 = WantFp16();

        if (!_fp16)
        {
            try
            {
                return _output.DuplicateOutput1(_device, 1, new[] { Format.B8G8R8A8_UNorm });
            }
            catch (Exception ex)
            {
                // Nothing here can write to the log, so carry the reason out for the engine
                // to report rather than silently changing format.
                LastFormatNote = "8-bit duplication was refused (" + ex.Message.Trim()
                               + "); fell back to FP16.";
                _fp16 = true;
                // Give DXGI a moment to let go of a slot the failed call may still be holding.
                Thread.Sleep(50);
            }
        }

        return _output.DuplicateOutput1(_device, 1, new[] { Format.R16G16B16A16_Float });
    }

    /// <summary>Set when the format actually used is not the one asked for. "" = nothing to say.</summary>
    public string LastFormatNote { get; private set; } = "";

    /// <summary>Read the output's current HDR state. If it cannot be read (the output is in a
    /// mode change), keep the last known state rather than briefly switching to the wrong one.</summary>
    private bool ReadHdrState()
    {
        try
        {
            var cs = _output.Description1.ColorSpace;
            return cs == ColorSpaceType.RgbFullG10NoneP709
                || cs == ColorSpaceType.RgbFullG2084NoneP2020;
        }
        catch { return InputIsHdr; }
    }

    /// <summary>HDR on/off at the monitor is picked up while running - otherwise the shader keeps
    /// using the wrong source curve after a switch (too dark, or blown out).</summary>
    public void RefreshSourceState() => InputIsHdr = ReadHdrState();

    /// <summary>True when a new frame was grabbed and copied; false on timeout.
    /// If the duplication is dead (after a failed recreate) the method returns false instead of
    /// throwing on a null reference - the render loop then decides about a reinit.</summary>
    public bool TryAcquire(ID3D11DeviceContext ctx, int timeoutMs = 16, Func<bool>? shouldCopy = null)
    {
        var dup = _dup;
        if (dup is null) return false;
        // AcquireNextFrame blocks in the kernel until the source produces a frame, so this is
        // where the render thread spends almost all of its time, at no CPU cost.
        Result r = dup.AcquireNextFrame((uint)timeoutMs, out OutduplFrameInfo frameInfo, out IDXGIResource? resource);
        if (r == Vortice.DXGI.ResultCode.WaitTimeout)
            return false;
        r.CheckError();

        // Not every wake-up is a new picture. DXGI also returns from AcquireNextFrame for a
        // CURSOR MOVE on its own, with LastPresentTime left at 0 - and a 1000 Hz mouse can
        // produce a thousand of those a second. Treating them as frames meant a full-screen
        // copy, a draw and a present for each one, so simply moving the mouse across the
        // source monitor cost more than the game being mirrored did.
        bool imageChanged = frameInfo.LastPresentTime != 0;
        bool cursorChanged = frameInfo.LastMouseUpdateTime != 0;
        bool drew = false;
        try
        {
            // Cursor position and shape are tracked whatever the pacer decides: it is a few
            // fields, and keeping them current means an accepted frame never draws a cursor
            // that has since moved.
            if (_drawCursor && cursorChanged) UpdateCursor(frameInfo);

            // A frame the pacer will drop still has to be released - holding it would stall the
            // source - but it does not have to be copied first. At a 240 Hz source under a
            // 60 fps cap that is three full-screen GPU copies saved out of every four.
            bool worthDrawing = imageChanged || (_drawCursor && cursorChanged);
            if (worthDrawing && (shouldCopy is null || shouldCopy()))
            {
                // Only the desktop image needs copying, and only when it actually changed: on
                // a cursor-only wake-up the picture already in the SRV is still correct and
                // all that moved is where the cursor gets drawn on top of it.
                if (imageChanged)
                {
                    using var tex = resource!.QueryInterface<ID3D11Texture2D>();
                    EnsureTarget(tex.Description);
                    ctx.CopyResource(_copyTex!, tex);
                }
                drew = true;
            }
        }
        finally
        {
            resource?.Dispose();
            dup.ReleaseFrame();
        }
        return drew;
    }

    private void EnsureTarget(Texture2DDescription src)
    {
        if (_copyTex != null && _copyTex.Description.Width == src.Width && _copyTex.Description.Height == src.Height)
            return;

        _srv?.Dispose();
        _copyTex?.Dispose();

        var desc = src;
        desc.BindFlags = BindFlags.ShaderResource;
        desc.Usage = ResourceUsage.Default;
        desc.CPUAccessFlags = CpuAccessFlags.None;
        desc.MiscFlags = ResourceOptionFlags.None;
        _copyTex = _device.CreateTexture2D(desc);
        _srv = _device.CreateShaderResourceView(_copyTex);
        Width = (int)src.Width;
        Height = (int)src.Height;
    }

    // -- Cursor: read position and shape ----------------------------------
    private void UpdateCursor(OutduplFrameInfo fi)
    {
        var dup = _dup;
        if (dup is null) return;
        try
        {
            if (fi.LastMouseUpdateTime != 0)
            {
                CursorVisible = fi.PointerPosition.Visible;
                CursorX = fi.PointerPosition.Position.X;
                CursorY = fi.PointerPosition.Position.Y;
            }
            if (fi.PointerShapeBufferSize == 0)
                return;

            int size = (int)fi.PointerShapeBufferSize;
            if (_shapeBuf == null || _shapeBuf.Length < size) _shapeBuf = new byte[size];
            var handle = GCHandle.Alloc(_shapeBuf, GCHandleType.Pinned);
            try
            {
                dup.GetFramePointerShape((uint)size, handle.AddrOfPinnedObject(), out uint _, out OutduplPointerShapeInfo info);
                BuildCursorTexture(_shapeBuf, info);
            }
            finally { handle.Free(); }
        }
        catch { /* the cursor is optional - on error simply do not draw it */ }
    }

    private void BuildCursorTexture(byte[] buf, OutduplPointerShapeInfo info)
    {
        int type = (int)info.Type;   // 1=MONOCHROME, 2=COLOR, 4=MASKED_COLOR
        int w = (int)info.Width;
        int h = (type == 1) ? (int)info.Height / 2 : (int)info.Height;
        int pitch = (int)info.Pitch;
        if (w <= 0 || h <= 0) return;

        var bgra = new byte[w * h * 4];
        if (type == 2 || type == 4) // COLOR / MASKED_COLOR
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int s = y * pitch + x * 4;
                    int d = (y * w + x) * 4;
                    byte b = buf[s], g = buf[s + 1], r = buf[s + 2], a = buf[s + 3];
                    bgra[d] = b; bgra[d + 1] = g; bgra[d + 2] = r;
                    if (type == 2) bgra[d + 3] = a;               // COLOR: real per-pixel alpha
                    else if (a == 0) bgra[d + 3] = 255;           // MASKED_COLOR, mask 0: replace -> opaque
                    else bgra[d + 3] = (byte)((b | g | r) == 0 ? 0 : 255); // mask FF: XOR - black leaves
                    // the screen untouched (transparent); any other colour inverts it, drawn as-is.
                    // Windows 11 delivers sized/coloured pointers this way on a canvas far bigger
                    // than the arrow - forcing it opaque drew a small cursor in a large black box.
                }
        }
        else // MONOCHROME (AND mask + XOR mask, 1bpp)
        {
            int xorOff = h * pitch;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int bytePos = x / 8, bit = 7 - (x % 8);
                    int a = (buf[y * pitch + bytePos] >> bit) & 1;
                    int xo = (buf[xorOff + y * pitch + bytePos] >> bit) & 1;
                    int d = (y * w + x) * 4;
                    if (a == 0 && xo == 0) { bgra[d + 3] = 255; }                                   // black, opaque
                    else if (a == 0 && xo == 1) { bgra[d] = bgra[d + 1] = bgra[d + 2] = bgra[d + 3] = 255; } // white, opaque
                    else if (a == 1 && xo == 0) { bgra[d + 3] = 0; }                                 // transparent
                    else { bgra[d + 3] = 255; }                                                       // invert -> black, opaque (approximation)
                }
        }

        _cursorSrv?.Dispose();
        _cursorTex?.Dispose();
        var desc = new Texture2DDescription
        {
            Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None, MiscFlags = ResourceOptionFlags.None,
        };
        var pin = GCHandle.Alloc(bgra, GCHandleType.Pinned);
        try
        {
            var data = new SubresourceData(pin.AddrOfPinnedObject(), (uint)(w * 4));
            _cursorTex = _device.CreateTexture2D(desc, new[] { data });
            _cursorSrv = _device.CreateShaderResourceView(_cursorTex);
            CursorW = w; CursorH = h;
        }
        finally { pin.Free(); }
    }

    /// <summary>Set the duplication up again after AccessLost (on the stored output).
    /// true = successfully recreated; false = failed (e.g. device lost, or still no access) - the
    /// capture is then left in a CLEAN dead state (`_dup == null`) instead of triggering an
    /// endless null-reference loop in the render loop as a half-corpse. On false the caller
    /// should rebuild the whole render chain (device + capture).</summary>
    public bool Recover()
    {
        try { _dup?.Dispose(); } catch { /* already gone - never mind */ }
        _dup = null;
        try
        {
            // Re-read the source state BEFORE rebuilding: the most common trigger for
            // ACCESS_LOST is a mode change - HDR on/off, say - and the format follows from it.
            RefreshSourceState();
            _dup = CreateDuplication();
            return true;
        }
        catch
        {
            _dup = null;
            return false;
        }
    }

    /// <summary>No-op: with monitor capture the renderer composites the cursor (delivered
    /// separately by DXGI), so there is no source-side live state to follow.</summary>
    public void ApplyLiveConfig(MirrorConfig cfg) => _drawCursor = cfg.ShowCursor;

    public void Dispose()
    {
        _cursorSrv?.Dispose();
        _cursorTex?.Dispose();
        _srv?.Dispose();
        _copyTex?.Dispose();
        _dup?.Dispose();
    }
}
