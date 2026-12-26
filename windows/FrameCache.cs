using System;
using System.Runtime.InteropServices;

// Keep only resting poses. Effects are composited after the cached body.
sealed class FrameCache
{
    const int Budget = 4 * 1024 * 1024;
    readonly byte[][] pixels = new byte[24][];
    readonly Pose[] poses = new Pose[24];
    Style style;
    Act act;
    float scale, ox, oy, heading;
    int width, height, count, next;
    int rate;
    double due;

    public bool Ready(double now, int fps)
    {
        if (fps != rate) { rate = fps; due = now; }
        if (now < due - 0.001) return false;
        due = Math.Max(due + 1.0 / fps, now + 0.5 / fps);
        return true;
    }

    public static int Rate(Act action, bool quiet)
    {
        if (quiet && action == Act.sleep) return 5;
        if (quiet && (action == Act.idle || action == Act.sit)) return 15;
        return action == Act.walk ? 30 : 60;
    }

    public bool Draw(Surface to, Animator a, Style s, RigFrame frame, float z, float x, float y)
    {
        int bytes = to.w * to.h * 4;
        if (s.animal != Animal.cat || s.hero != Power.none || s.accessory == Accessory.cape ||
            (a.act != Act.sleep && a.act != Act.sit) || a.t < 1.5f || bytes > Budget / 2)
            return false;

        if (style != s || act != a.act || scale != z || width != to.w || height != to.h ||
            Math.Abs(heading - a.heading) > 0.002f || Math.Abs(ox - x) * z > 0.1f || Math.Abs(oy - y) * z > 0.1f)
        {
            if (width != to.w || height != to.h) Array.Clear(pixels, 0, pixels.Length);
            style = s; act = a.act; scale = z; width = to.w; height = to.h;
            heading = a.heading; ox = x; oy = y; count = next = 0;
        }

        var p = a.pose;
        for (int i = 0; i < count; i++)
        {
            var q = poses[i];
            // Preserve blinks and ear twitches; tolerate subpixel breathing and tail motion.
            if (Math.Abs(p.head.z - q.head.z) * z > 0.24f || Math.Abs(p.eyeOpen - q.eyeOpen) > 0.04f ||
                Math.Abs(p.earBack - q.earBack) * z > 0.015f || Math.Abs(p.headYaw - q.headYaw) > 0.005f ||
                Math.Abs(p.tailSide - q.tailSide) * z > 0.01f || Math.Abs(p.tailCurl - q.tailCurl) * z > 0.01f ||
                Math.Abs(p.tailSideCurl - q.tailSideCurl) * z > 0.01f) continue;
            Native.GdiFlush();
            Marshal.Copy(pixels[i], 0, to.bits, bytes);
            return true;
        }

        Renderer.Shared.Draw(frame, to, z, x, y);
        if (pixels[next] == null) pixels[next] = new byte[bytes];
        Marshal.Copy(to.bits, pixels[next], 0, bytes);
        poses[next] = p;
        count = Math.Max(count, next + 1);
        next = (next + 1) % Math.Min(pixels.Length, Budget / bytes);
        return true;
    }
}
