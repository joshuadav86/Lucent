using Vortice.Direct3D11;

namespace Lucent.Visualizer;

/// <summary>
/// Asks the graphics card how long it spent drawing a frame. The frame rate can't say: it's held to the
/// screen's refresh, so a visual drawn in a tenth of a frame's time and one that only just makes it look the
/// same. <see cref="AutoResolution"/> uses the answer to tell when there's room to draw more pixels than the
/// window has. The card answers a few frames late, so one frame is timed at a time and
/// <see cref="Seconds"/> is the latest answer.
/// </summary>
internal sealed class DrawTimer : IDisposable
{
    private readonly ID3D11Query _steady;
    private readonly ID3D11Query _start;
    private readonly ID3D11Query _end;
    private bool _timing;
    private bool _waiting;
    private int _framesWaited;

    /// <summary>An answer this many frames late isn't coming: the last one is dropped rather than trusted for ever.</summary>
    private const int GivenUpAfterFrames = 240;

    private DrawTimer(ID3D11Device device)
    {
        // "Disjoint" is the card's word for a stretch its clock can't be trusted over (it changed speed, or
        // the laptop went onto battery): the two times inside one are thrown away.
        _steady = device.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
        _start = device.CreateQuery(new QueryDescription(QueryType.Timestamp));
        _end = device.CreateQuery(new QueryDescription(QueryType.Timestamp));
    }

    /// <summary>The card's time for the last frame it answered about, in seconds, or 0 before the first answer.</summary>
    public double Seconds { get; private set; }

    /// <summary>A timer for this device, or null if its driver has no such clock, in which case nothing is timed.</summary>
    public static DrawTimer? TryCreate(ID3D11Device device)
    {
        try
        {
            return new DrawTimer(device);
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            return null;
        }
    }

    /// <summary>Call before drawing a frame. Starts timing it unless the card still owes the last answer.</summary>
    public void Begin(ID3D11DeviceContext context)
    {
        if (_waiting && !TryRead(context))
        {
            if (++_framesWaited > GivenUpAfterFrames)
            {
                Seconds = 0;
            }

            return;
        }

        context.Begin(_steady);
        context.End(_start);
        _timing = true;
    }

    /// <summary>Call when the frame's drawing has all been asked for, before it's shown.</summary>
    public void End(ID3D11DeviceContext context)
    {
        if (!_timing)
        {
            return;
        }

        context.End(_end);
        context.End(_steady);
        _timing = false;
        _waiting = true;
    }

    /// <summary>Reads the answer if all of it is in, without making the card hurry. True once it's been read.</summary>
    private bool TryRead(ID3D11DeviceContext context)
    {
        if (!context.GetData(_steady, AsyncGetDataFlags.DoNotFlush, out QueryDataTimestampDisjoint steady)
            || !context.GetData(_start, AsyncGetDataFlags.DoNotFlush, out ulong start)
            || !context.GetData(_end, AsyncGetDataFlags.DoNotFlush, out ulong end))
        {
            return false;
        }

        _waiting = false;
        _framesWaited = 0;
        Seconds = !steady.Disjoint && steady.Frequency > 0 && end >= start ? (end - start) / (double)steady.Frequency : 0;

        return true;
    }

    public void Dispose()
    {
        _steady.Dispose();
        _start.Dispose();
        _end.Dispose();
    }
}
