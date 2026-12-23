using Lucent.Settings;

namespace Lucent.Visualizer;

/// <summary>
/// The Automatic resolution: draws a visual that can't keep up with the screen at fewer pixels until it
/// can, and goes back up when there's room. A visual the graphics card draws with a lot of time to spare
/// is drawn at more pixels than the window has and shrunk to it (supersampling), which smooths edges and
/// fine lines; that never costs frame rate, and it's given up the moment a frame is late. Shared by the
/// Windows and Mac renderers, which call <see cref="Frame"/> after showing each frame and draw at
/// <see cref="PixelShare"/> of the window's pixels.
/// </summary>
public sealed class AutoResolution
{
    /// <summary>
    /// The share of the window's pixels each step draws. Above the window's own size: twice, one and a half
    /// times and one and a quarter times as many pixels each way. Below it, each step about a fifth fewer.
    /// </summary>
    private static readonly double[] Shares = { 4.0, 2.25, 1.5625, 1.0, 0.8, 0.64, 0.512, 0.41, 0.33, 0.26 };

    /// <summary>The step that draws the window's own pixels.</summary>
    private const int Full = 3;

    /// <summary>
    /// The most pixels drawn above the window's size: about two 4K screens' worth. Each of the pictures the
    /// engine keeps at that size takes 8 bytes a pixel, so this holds them to about 130 MB apiece: two for
    /// every visual, and a third for one made of particles. (The two a change of visual needs are only ever
    /// made at the window's size, as nothing is drawn above it then.)
    /// </summary>
    private const double MostPixels = 2.0 * 3840 * 2160;

    /// <summary>
    /// A bigger size is tried only if the graphics card should then be busy for no more than this share of
    /// each frame's time. Under a half, so the change from one visual to the next, which draws both, still fits.
    /// </summary>
    private const double SpareShare = 0.45;

    /// <summary>Above the window's size, the frame rate has to stay this close to the screen's (or the Power mode's) own.</summary>
    private const double KeepsUp = 0.9;

    /// <summary>How long each frame rate measurement lasts.</summary>
    private const double MeasureSeconds = 0.5;

    /// <summary>Slow measurements in a row before drawing smaller, so one hitch doesn't count.</summary>
    private const int SlowMeasurementsToStepDown = 2;

    /// <summary>How long a visual has to keep up before trying a bigger size.</summary>
    private const double GoodSecondsToStepUp = 2.0;

    /// <summary>A gap this long between frames means the window was hidden or off screen, not slow.</summary>
    private const double PausedGapSeconds = 0.9;

    /// <summary>How long after a visual starts (and compiles) before measuring it.</summary>
    private const double SettleSeconds = 1.0;

    /// <summary>How long after the Power mode changes before measuring: frames already queued still show at the old pace.</summary>
    private const double PowerSettleSeconds = 0.3;

    /// <summary>A measurement this far under the goal steps down at once, without waiting for a second one.</summary>
    private const double FarTooSlow = 0.6;

    /// <summary>
    /// The step each visual last settled on in each power setting (frame rate goal and pixel share), so it
    /// starts there next time. Power saver and Smoothest need different steps from the same visual.
    /// </summary>
    private readonly Dictionary<(int Preset, int Goal, int PowerPercent), int> _settled = new();

    /// <summary>
    /// The size above the window's that each visual last failed to keep up at, and until when that's held
    /// against it: for that long only smaller sizes are tried, so it settles on one that works instead of
    /// trying the same one again and again.
    /// </summary>
    private readonly Dictionary<(int Preset, int Goal, int PowerPercent), (int Step, double Until)> _tooBig = new();

    /// <summary>How long a size above the window's that was too slow is held against a visual.</summary>
    private const double TooBigSeconds = 600.0;

    private int _step = Full;
    private int _top = Full;
    private long _windowPixels;
    private int _noRoomStep = -1;
    private double _drawSeconds;
    private int _drawFrames;
    private int _tooSlowStep = -1;
    private int _lastTooSlow = -1;
    private int _cameUpFrom = -1;
    private double _tooSlowUntil;
    private double _forgetSeconds = 30.0;
    private int _preset = int.MinValue;
    private double _goal;
    private double _powerShare = 1.0;
    private double _measureStart = -1.0;
    private double _lastFrame = -1.0;
    private double _ignoreUntil;
    private int _frames;
    private int _slowMeasurements;
    private double _goodSeconds;

    /// <summary>
    /// The share of the window's pixels to draw: 1 for all of them, down to about a quarter for a visual
    /// that can't keep up, and up to 4 (twice as many each way) for one drawn with time to spare.
    /// </summary>
    public double PixelShare => Shares[_step];

    /// <summary>
    /// <see cref="PixelShare"/>, held to <paramref name="mostShare"/>, for a window of
    /// <paramref name="windowPixels"/> pixels. The renderers size their pictures with this before each frame,
    /// so the frame in which the Power mode changes or a change of visual begins is never drawn at more than
    /// is allowed. And a size above the window's was measured for the window as it was: when the window's
    /// size changes (going full screen, or an edge being dragged), it's back to the window's own size until
    /// the graphics card's time has been measured again, rather than the old share of a bigger window.
    /// </summary>
    public double PixelShareWithin(double mostShare, long windowPixels)
    {
        if (windowPixels != _windowPixels)
        {
            if (_step < Full && _windowPixels > 0)
            {
                _step = Full;
                _cameUpFrom = -1;
                Restart();
            }

            _windowPixels = windowPixels;
        }

        return Shares[Math.Max(_step, TopFor(mostShare))];
    }

    /// <summary>
    /// The graphics card had no room for pictures of the size just asked for (one above the window's): back
    /// to the window's own size, and neither that size nor a bigger one is tried again while Lucent runs.
    /// </summary>
    public void NoRoom()
    {
        if (_step >= Full)
        {
            return;
        }

        _noRoomStep = Math.Max(_noRoomStep, _step);
        _step = Full;
        _cameUpFrom = -1;
        Restart();
    }

    /// <summary>The biggest step that draws no more than <paramref name="mostShare"/> of the window's pixels.</summary>
    private static int TopFor(double mostShare)
    {
        var top = Full;
        while (top > 0 && Shares[top - 1] <= mostShare * 1.001)
        {
            top--;
        }

        return top;
    }

    /// <summary>
    /// The biggest share a window of this many pixels may be drawn at: its own size, or more in the Smoothest
    /// power mode (the only one that spends spare power on a sharper picture), up to <see cref="MostPixels"/>.
    /// </summary>
    public static double MostShare(int windowPixels, PowerMode mode) =>
        mode == PowerMode.Smoothest ? Math.Clamp(MostPixels / Math.Max(1, windowPixels), 1.0, Shares[0]) : 1.0;

    /// <summary>
    /// Call once each frame is shown, with the time in seconds, the frame rate the screen and Power mode
    /// allow, the visual on screen, and the share of pixels the Power mode draws (half in Power saver; this
    /// class's <see cref="PixelShare"/> is taken of what's left). <paramref name="drawSeconds"/> is how long
    /// the graphics card took over a recent frame (0 if it can't say), and <paramref name="mostShare"/> the
    /// biggest share allowed (<see cref="MostShare"/>); left out, nothing is drawn above the window's size.
    /// Returns true when <see cref="PixelShare"/> changed.
    /// </summary>
    public bool Frame(double now, int refreshRate, int preset, double powerShare = 1.0, double drawSeconds = 0.0, double mostShare = 1.0)
    {
        // Aim for the screen's own rate, but no higher than 60: past that, sharpness matters more.
        var goal = Math.Clamp(refreshRate, 24, 60) * 0.9;
        powerShare = Math.Clamp(powerShare, 0.05, 1.0);
        _top = TopFor(mostShare);
        if (preset == _preset && (Math.Abs(goal - _goal) > 0.5 || Math.Abs(powerShare - _powerShare) > 0.01))
        {
            return PowerChanged(now, goal, powerShare);
        }

        _goal = goal;
        _powerShare = powerShare;
        if (preset != _preset)
        {
            // A visual starts at the size it last settled on, or full size the first time, and stays
            // there a while before trying bigger. It never starts above the window's size, even if it
            // settled there before: the visual it takes over from is drawn at the same size until it has
            // faded out, and that one may be far heavier. Once the card's time says there's room, it goes up.
            _preset = preset;
            _lastFrame = now;
            var known = _settled.TryGetValue(Key(), out var settled);
            var start = known ? Math.Max(settled, Full) : Full;
            _forgetSeconds = 30.0;
            _tooSlowStep = known && settled >= Full ? start - 1 : -1;
            _lastTooSlow = _tooSlowStep;
            _cameUpFrom = -1;
            _tooSlowUntil = now + _forgetSeconds;
            _ignoreUntil = now + SettleSeconds;
            var changed = _step != start;
            _step = start;
            Restart();
            return changed;
        }

        var gap = _lastFrame < 0 ? 0 : now - _lastFrame;
        _lastFrame = now;
        if (_step < _top)
        {
            // The window grew, the Power mode changed, or a change of visual began, and this size is now
            // more than is allowed.
            _step = _top;
            Restart();
            return true;
        }

        if (now < _ignoreUntil || gap > PausedGapSeconds)
        {
            Restart();
            return false;
        }

        if (_measureStart < 0)
        {
            _measureStart = now;
            _frames = 0;
            return false;
        }

        _frames++;
        if (drawSeconds > 0)
        {
            _drawSeconds += drawSeconds;
            _drawFrames++;
        }

        var elapsed = now - _measureStart;
        if (elapsed < MeasureSeconds)
        {
            return false;
        }

        var frameRate = _frames / elapsed;
        var drawTime = _drawFrames > 0 ? _drawSeconds / _drawFrames : 0.0;
        _measureStart = now;
        _frames = 0;
        _drawSeconds = 0;
        _drawFrames = 0;

        if (_tooSlowStep >= 0 && now >= _tooSlowUntil)
        {
            _tooSlowStep = -1;
        }

        // Above the window's size is a luxury: it has to hold the whole frame rate the screen and Power mode
        // allow, not just the goal, and one slow measurement ends it.
        var above = _step < Full;
        if (above)
        {
            goal = Math.Max(goal, refreshRate * KeepsUp);
        }

        if (frameRate < goal)
        {
            _goodSeconds = 0;
            if ((!above && ++_slowMeasurements < SlowMeasurementsToStepDown && frameRate >= goal * FarTooSlow) || _step == Shares.Length - 1)
            {
                return false;
            }

            // Straight after a step up, the size it came from kept up: go back there. Otherwise jump
            // towards the share that should keep up. Drawing time goes roughly with pixels, but a frame
            // rate held to the screen's refresh hides how close it came, so go only halfway (in steps).
            var next = _step + 1;
            if (_cameUpFrom > _step)
            {
                next = _cameUpFrom;
            }
            else
            {
                var needed = Shares[_step] * Math.Sqrt(frameRate / goal);
                while (next < Shares.Length - 1 && Shares[next] > needed)
                {
                    next++;
                }
            }

            if (above)
            {
                // Straight back to the window's own size, whichever bigger size it was: below it, the usual
                // goal decides.
                next = Full;
            }

            // Coming back to a size that was too slow last time means it still is: wait longer before trying
            // it again. Above the window's size, any bigger size failing again counts.
            if (_step == _lastTooSlow || (above && _lastTooSlow >= 0 && _lastTooSlow < Full))
            {
                _forgetSeconds = Math.Min(_forgetSeconds * 2, 300.0);
            }

            // After a bigger size was too slow, none of them is tried until the wait is over, and then only
            // smaller ones than it.
            if (above)
            {
                _tooBig[Key()] = (_step, now + TooBigSeconds);
            }

            _tooSlowStep = above ? Full - 1 : _step;
            _lastTooSlow = _step;
            _tooSlowUntil = now + _forgetSeconds;
            _step = next;
            _cameUpFrom = -1;
            _settled[Key()] = _step;
            Restart();
            return true;
        }

        _slowMeasurements = 0;
        _goodSeconds += elapsed;
        var biggest = Math.Max(Math.Max(_top, _tooSlowStep + 1), _noRoomStep + 1);
        if (_tooBig.TryGetValue(Key(), out var tooBig) && now < tooBig.Until)
        {
            biggest = Math.Max(biggest, tooBig.Step + 1);
        }

        if (_step <= biggest || _goodSeconds < GoodSecondsToStepUp)
        {
            return false;
        }

        // Below the window's size, the screen's refresh caps the frame rate, so there's no telling how much
        // room there is: try one step up.
        var bigger = _step - 1;
        if (_step <= Full)
        {
            // Going above the window's size is never a guess. The graphics card's own time for a frame goes
            // roughly with the pixels drawn, so it says which sizes would leave the card idle for more than
            // half of each frame: go straight to the biggest of them, in one change. And only while every
            // frame the screen and Power mode allow is being shown: if something else is holding the frame
            // rate down, a bigger size would be given up again at once.
            bigger = _step;
            while (bigger > biggest && drawTime * Shares[bigger - 1] / Shares[_step] * refreshRate <= SpareShare)
            {
                bigger--;
            }

            if (drawTime <= 0 || bigger == _step || frameRate < refreshRate * KeepsUp)
            {
                return false;
            }
        }

        _cameUpFrom = _step;
        _step = bigger;
        _settled[Key()] = _step;
        Restart();
        return true;
    }

    /// <summary>
    /// The Power mode (or the screen) changed while a visual is on: the frame rate goal, the share of pixels
    /// drawn, or both. Waiting to measure its way there took seconds of slow frames, a step at a time, so
    /// jump straight to a size that should keep up: the one this visual settled on in this setting before,
    /// or one worked out from the work it managed just now.
    /// </summary>
    private bool PowerChanged(double now, double goal, double powerShare)
    {
        // Frames a second times pixels each frame: how much more (or less) work the new setting asks for.
        var demand = goal * powerShare / (_goal * _powerShare);
        _settled[Key()] = _step;
        _goal = goal;
        _powerShare = powerShare;
        var start = _step;
        var known = _settled.TryGetValue(Key(), out var settled);
        if (known)
        {
            start = settled;
        }
        else if (_step < Full)
        {
            // Above the window's size there was time to spare, but how much the new setting leaves is for
            // the card's time to say.
            start = Full;
        }
        else if (demand > 1.01)
        {
            // More work. The size it drew at kept up, but how close it came is hidden by the frame rate
            // limit, so go only halfway (in steps) towards the size that matches the old work. If that is
            // still too slow, the far-too-slow rule steps down after one measurement.
            var needed = Shares[_step] / demand;
            var full = _step;
            while (full < Shares.Length - 1 && Shares[full] > needed * 1.01)
            {
                full++;
            }

            start = _step + (full - _step + 1) / 2;
        }
        else if (demand < 0.99)
        {
            // Less work: the size that asks for no more than it managed just now keeps up for sure. Never
            // to above the window's size, which waits for the graphics card's time to say there's room.
            var allowed = Shares[_step] / demand;
            while (start > Full && Shares[start - 1] <= allowed * 1.01)
            {
                start--;
            }
        }

        // A size it settled on before waits a while before trying bigger, as when a visual starts; a worked
        // out one may have room to spare, so it can try bigger as soon as it keeps up. Never straight to
        // above the window's size, as when a visual starts.
        _tooSlowStep = known && settled >= Full ? start - 1 : -1;
        start = Math.Max(start, Full);
        _lastTooSlow = start > Full ? start - 1 : _tooSlowStep;
        _cameUpFrom = -1;
        _forgetSeconds = 30.0;
        _tooSlowUntil = now + _forgetSeconds;
        _ignoreUntil = now + PowerSettleSeconds;
        _lastFrame = now;
        var changed = _step != start;
        _step = start;
        Restart();
        return changed;
    }

    private (int, int, int) Key() => (_preset, (int)Math.Round(_goal), (int)Math.Round(_powerShare * 100));

    /// <summary>Starts measuring afresh: the frames just after a size change are slower than the rest.</summary>
    private void Restart()
    {
        _measureStart = -1.0;
        _frames = 0;
        _drawSeconds = 0;
        _drawFrames = 0;
        _slowMeasurements = 0;
        _goodSeconds = 0;
    }
}
