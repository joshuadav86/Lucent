// Name: Tiddlywinks
// A games board that keeps dividing itself: the screen splits into boxes, the boxes into smaller boxes, and
// every box holds one flat counter in red, violet, blue, amber, or aqua. The walls slide in time with the bar,
// each counter lights with its own part of the music (bass on the left, treble on the right) and throws a ring
// on the beat. Quiet passages leave a few big boxes and intense ones split the board finer and finer. A build-up
// squeezes it back to a few glowing boxes and the drop bursts it open into hundreds of counters. The colours
// change every eight beats.
// Family: Music-shaped
// Tags: Colourful, Geometric, Energetic
// Added: 2026-12-09 10:00

static const int TwDepth = 9;

// How loud the music is at x (0 deep bass, 1 high treble), stretched so that ordinary music swings it most of
// the way between 0 and 1 instead of sitting near the top. Three taps, so one narrow note can't make it flicker.
float twLoud(float x)
{
    float s = (spectrum(x - 0.03) + spectrum(x) + spectrum(x + 0.03)) / 3.0;
    return saturate((s - 0.56 + 0.5 * x) / 0.4);
}

// One of five counter colours from colour set number `which`.
float3 twInk(float pick, float which)
{
    float k = floor(pick * 4.999);
    float s = wrap(which, 3.0);
    float3 a = k < 0.5 ? float3(0.95, 0.03, 0.1) : k < 1.5 ? float3(0.42, 0.04, 0.62) : k < 2.5 ? float3(0.05, 0.32, 1.0) : k < 3.5 ? float3(1.0, 0.58, 0.06) : float3(0.1, 0.95, 0.8);
    float3 b = k < 0.5 ? float3(1.0, 0.12, 0.5) : k < 1.5 ? float3(1.0, 0.36, 0.05) : k < 2.5 ? float3(0.98, 0.82, 0.1) : k < 3.5 ? float3(0.1, 0.8, 0.5) : float3(0.2, 0.5, 1.0);
    float3 c = k < 0.5 ? float3(0.55, 0.9, 0.1) : k < 1.5 ? float3(0.0, 0.6, 0.62) : k < 2.5 ? float3(0.95, 0.9, 0.72) : k < 3.5 ? float3(1.0, 0.3, 0.25) : float3(0.3, 0.18, 0.9);
    return s < 0.5 ? a : s < 1.5 ? b : c;
}

float3 Render(float2 uv, float2 p)
{
    float e = pixelSize();

    // How intense this part of the song is (Lucent eases it even when it only listens live).
    float drive = saturate(Intensity);
    float swing = 2.0 * PI * BarPhase;
    // Seconds since a drop landed (DropPulse fades as exp(-1.5 s)), so the drop can burst the board open
    // over a moment rather than in one frame.
    float sinceDrop = DropPulse > 0.002 ? -log(DropPulse) / 1.5 : 10.0;

    // Split the screen again and again. Every wall slides for ever, and a wall that reaches the side of its
    // box closes that half up, so boxes are born and swallowed without anything ever popping.
    float2 lo = float2(-Aspect, -1.0);
    float2 hi = float2(Aspect, 1.0);
    float id = 1.0;
    [loop]
    for (int d = 0; d < TwDepth; d++)
    {
        float fd = (float)d;
        float h1 = hash(float2(id, 3.0 + fd));
        float h2 = hash(float2(id + 71.0, 11.0 + fd));
        float h3 = hash(float2(id + 13.0, 29.0 + fd));
        float upright = fmod(fd + step(0.7, h1), 2.0) < 0.5 ? 1.0 : 0.0;   // 1: the wall stands up and splits left from right

        float s = sin(Time * (0.1 + 0.22 * h2) + h3 * 2.0 * PI + 0.05 * sin(swing + h1 * 2.0 * PI));
        float steady = 0.5 + 0.24 * s;                                    // the first walls only wander
        float restless = smoothstep(-0.85, 0.85, s);                      // deeper ones close right up and reopen
        float t = lerp(steady, lerp(steady, restless, 0.75), saturate((fd - 1.0) / 2.0));

        // The finest walls only open when the song is playing hard. A build-up squeezes them shut, and the drop
        // throws them open again in a quick burst from the biggest boxes down to the smallest.
        float need = 0.12 * (fd - 3.0) + 0.1 * h2;
        float want = lerp(drive, 0.15, saturate(BuildUp));
        float burst = smoothstep(0.0, 0.3 + 0.07 * (fd - 3.0), sinceDrop);
        want = lerp(want, lerp(0.15, saturate(drive + 0.5 * DropPulse), burst), step(sinceDrop, 4.0));
        float open = smoothstep(need - 0.14, need + 0.16, want);
        t = lerp(step(0.5, h3), t, fd < 3.5 ? 1.0 : open);

        float a = upright > 0.5 ? lo.x : lo.y;
        float b = upright > 0.5 ? hi.x : hi.y;
        float wall = lerp(a, b, t);
        float here = upright > 0.5 ? p.x : p.y;
        if (here < wall)
        {
            if (upright > 0.5) hi.x = wall; else hi.y = wall;
            id = id * 2.0;
        }
        else
        {
            if (upright > 0.5) lo.x = wall; else lo.y = wall;
            id = id * 2.0 + 1.0;
        }
    }

    float2 size = hi - lo;
    float2 mid = 0.5 * (lo + hi);
    float least = min(size.x, size.y);
    float2 q = p - mid;

    float pick = hash(float2(id, 5.0));
    float kind = hash(float2(id, 47.0));

    // The colours change every eight beats, each box turning over in its own moment of the last beat.
    float turn = BeatGlide / 8.0;
    float colours = floor(turn) + smoothstep(0.72 + 0.14 * kind, 0.86 + 0.14 * kind, frac(turn));
    float3 ink = lerp(twInk(pick, floor(colours)), twInk(pick, floor(colours) + 1.0), frac(colours));
    float3 ink2 = lerp(twInk(frac(pick + 0.4), floor(colours)), twInk(frac(pick + 0.4), floor(colours) + 1.0), frac(colours));

    // What this box hears: bass on the left of the screen, treble on the right.
    float band = 0.08 + 0.64 * saturate(0.5 + 0.5 * mid.x / max(Aspect, 0.3));
    float heard = twLoud(band);
    float lit = 0.36 + 0.15 * drive + 0.75 * heard + 0.35 * BuildUp + 0.5 * DropPulse;

    // The beat, as time since it landed, reaching the boxes near the middle first.
    float since = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    float late = saturate(since * 1.6 - 0.35 * length(mid) / max(Aspect, 1.0));

    // The box itself: a dark enamel tile with a fine rim.
    float3 colour = ink * (0.08 + 0.06 * heard) + float3(0.006, 0.004, 0.014);
    float2 toWall = 0.5 * size - abs(q);
    float edge = min(toWall.x, toWall.y);
    float rim = smoothstep(1.6 * e, 0.6 * e, edge);
    colour = lerp(colour, ink * (0.5 + 0.45 * lit + 0.4 * BuildUp), rim * smoothstep(0.0, 4.0 * e, least));

    // The counter. Three sorts: a plain disc, a hoop, and a disc with a second colour in its middle.
    float r = 0.31 * least * (0.94 + 0.08 * BeatSwell);
    float dist = length(q);
    float soft = 1.2 * e;
    float disc = smoothstep(r + soft, r - soft, dist);
    float3 face = ink * lit;
    if (kind < 0.22)
        disc *= smoothstep(0.62 * r - soft, 0.62 * r + soft, dist);
    else if (kind < 0.5)
        face = lerp(ink2 * lit, face, smoothstep(0.42 * r - soft, 0.42 * r + soft, dist));
    colour = lerp(colour, face, disc * smoothstep(1.5 * e, 5.0 * e, least));

    // On the beat each counter throws a ring that runs out to the wall of its box.
    float reach = lerp(r, 0.5 * least, late);
    float ring = smoothstep(2.2 * e + 0.012 * least, 0.0, abs(dist - reach)) * smoothstep(0.02, 0.12, late) * (1.0 - late) * (1.0 - late);
    colour += ink * ring * (0.5 + 0.6 * drive + 0.6 * BuildUp) * step(r, dist) * smoothstep(3.0 * e, 10.0 * e, least);

    return colour;
}
