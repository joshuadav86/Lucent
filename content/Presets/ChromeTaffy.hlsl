// Name: Chrome Taffy
// A sheet of molten chrome, pulled and folded like taffy, rolls slowly across the screen and mirrors a studio of
// candy-coloured lights: rose, tangerine, gold, aqua, and violet stream through every fold and pool in the creases.
// A swell rolls through the folds on every beat, each studio light shines with its own
// part of the music, every beat sends a gleam of colour racing along the folds, and the lights trade colours every
// eight beats.
// Family: Organic
// Tags: Colourful, 3D
// Added: 2026-12-08 15:00

// The chrome is a height field seen from straight above: a few long folds, bent by two layers of slow flow,
// with finer pleats riding on them. Its colour is nothing but the studio it reflects, so the marbled bands come
// from the shape of the folds, not from paint.

static const float CtFlow = 0.11;       // how fast the chrome rolls along

// The beat as a travelling wave: 0 on the beat, rising to 1 by the next. While no beat is followed it falls
// back on how long ago a beat was heard.
float ctSinceBeat()
{
    return SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
}

// The music, shaped so a real song's steady, high spectrum still swings: three taps averaged, a soft curve.
float ctBand(float x)
{
    float s = (spectrum(x - 0.04) + spectrum(x) + spectrum(x + 0.04)) / 3.0;
    return saturate((s - 0.48 + 0.5 * x) / 0.55);
}

// Where a point of the sheet has been carried by the flow, so the folds bend, merge, and part.
float2 ctFlowed(float2 p, float t)
{
    float2 q = rotate(p, 0.42 + 0.07 * sin(Time * 0.2)) * float2(1.0, 1.35);
    q += 0.55 * float2(sin(q.y * 1.17 + t * 1.9), cos(q.x * 0.93 - t * 1.4 + 0.6));
    q += 0.27 * float2(cos(q.y * 2.03 - t * 1.1 + 1.7), sin(q.x * 1.76 + t * 1.6));
    return q;
}

// Height of the chrome at p. Rounded crests and deep creases: each fold is a sine pushed through its own
// curve, so the tops stay full and the valleys pinch.
float ctHeight(float2 p, float t, float swell, float phase)
{
    float2 w = ctFlowed(p, t);
    float a = sin(w.x * 2.1 + 0.8 * sin(w.y * 0.9 + t * 0.7));
    a = a - 0.3 * a * a * a;
    float b = sin(w.x * 3.7 - w.y * 1.3 + 2.1 + 0.6 * cos(w.y * 1.6 - t));
    float c = sin(w.x * 6.3 + w.y * 0.8 - t * 2.3 + 0.5 * b);
    float big = sin(dot(w, float2(0.55, 0.32)) * 1.6 - t * 0.6);
    // A swell crossing the sheet once per beat, crest passing every point in time with the music.
    float beatWave = sin(dot(p, float2(1.6, 0.7)) - 2.0 * PI * phase);
    return 0.46 * a + 0.24 * b + 0.09 * c + 0.22 * big + swell * beatWave;
}

// The music for light i (taken round the five).
float ctPick(float i, float3 bands0, float2 bands1)
{
    i = wrap(i, 5.0);
    return i < 0.5 ? bands0.x : (i < 1.5 ? bands0.y : (i < 2.5 ? bands0.z : (i < 3.5 ? bands1.x : bands1.y)));
}

// One of the studio's five colours, shining with its own part of the music: rose the bass, tangerine the low
// mids, gold the mids, aqua the highs, and violet the air at the top.
float3 ctColour(float i, float3 bands0, float2 bands1)
{
    i = wrap(i, 5.0);
    float3 c = i < 0.5 ? float3(1.55, 0.26, 0.72) : (i < 1.5 ? float3(1.65, 0.62, 0.12) : (i < 2.5 ? float3(1.45, 1.12, 0.28) : (i < 3.5 ? float3(0.18, 1.15, 1.35) : float3(0.62, 0.26, 1.55))));
    return c * (0.78 + 0.42 * ctPick(i, bands0, bands1));
}

// Light k of the studio: k steps through the five colours, and between whole steps one fades into the next.
float3 ctLight(float k, float3 bands0, float2 bands1)
{
    float i = floor(k);
    return lerp(ctColour(i, bands0, bands1), ctColour(i + 1.0, bands0, bands1), smoothstep(0.0, 1.0, k - i));
}

// What the chrome sees in direction r: a dome painted in spiralling bands of the five colours, crisp where they
// meet (a dark seam, then a bright edge), with long softboxes round it that each glow with their own part of the
// music, and a pearl light overhead.
float3 ctStudio(float3 r, float drift, float swap, float3 bands0, float2 bands1)
{
    // How far the bands move from one pixel to the next, so seams and edges stay soft enough not to shimmer
    // where the folds bend the reflection sharply (and fade where they would be thinner than a pixel).
    float3 dr = fwidth(r);
    float aa = length(dr.xy) / max(length(r.xy), 0.15) * (5.0 / (2.0 * PI)) + dr.z * 2.6;
    float fine = 0.04 / (0.04 + 2.0 * aa);

    float around = atan2(r.y, r.x) / (2.0 * PI) + 0.5;     // 0..1 round the dome
    float up = saturate(r.z);                             // 1 straight overhead

    // Bands that spiral up the dome, so a fold mirrors them as stripes that bend with it.
    float s = around * 5.0 + up * 2.6 + drift;
    float k = floor(s);
    float f = frac(s);
    // The bands hold their places; the colours in them trade every eight beats (swap).
    float3 c0 = ctLight(k + swap, bands0, bands1);
    float3 c1 = ctLight(k + 1.0 + swap, bands0, bands1);
    float3 wall = lerp(c0, c1, smoothstep(0.9 - aa, 0.97 + aa, f));
    wall *= lerp(0.7, 1.08, smoothstep(0.0, 0.85, f));                 // each band brightens toward its far edge
    float seam = smoothstep(0.045 + aa, 0.01, abs(f - 0.935)) * fine;    // a dark seam where two meet
    float edge = smoothstep(0.04 + aa, 0.005, abs(f - 0.865)) * fine;    // and a bright edge just before it
    wall = wall * (1.0 - 0.75 * seam) + float3(1.0, 0.96, 1.0) * edge * 0.55;

    // Softboxes: bright stripes round the dome, each lit by a band of the music.
    float stripes = 0.0;
    [unroll]
    for (int i = 0; i < 5; i++)
    {
        float centre = (i + 0.5) / 5.0;
        float d = abs(frac(around - centre + 0.5) - 0.5);
        float box = smoothstep(0.028 + 0.2 * aa, 0.012, d) * smoothstep(0.1, 0.22, up) * smoothstep(0.8, 0.62, up);
        stripes += box * fine * (0.25 + 0.85 * ctPick(i, bands0, bands1));
    }

    float3 pearl = float3(1.28, 1.2, 1.3);
    float3 sky = lerp(wall, pearl, smoothstep(0.74, 0.93, up));
    // Below the walls the studio is dark jewel tones, navy into plum into deep teal, never a dimmed wall (a
    // dimmed gold is only brown).
    float3 jewel = 0.5 + 0.5 * cos(2.0 * PI * (around * 2.0 + drift * 0.3 + swap * 0.4 + float3(0.0, 0.33, 0.67)));
    float3 floorShade = lerp(float3(0.06, 0.05, 0.28), float3(0.3, 0.04, 0.32), jewel.x) + float3(0.0, 0.14, 0.16) * jewel.y * jewel.z;
    float3 c = lerp(floorShade, sky, smoothstep(-0.45, -0.12, r.z));
    // Two small key lights high in the dome, mirrored as hard glints along the crests of the folds.
    float glint = pow(saturate(dot(r, normalize(float3(-0.35, 0.3, 0.88)))), 90.0) + 0.7 * pow(saturate(dot(r, normalize(float3(0.45, -0.2, 0.87)))), 140.0);
    return c + (float3(1.0, 0.97, 1.0) * 0.6 + wall * 0.5) * stripes + float3(1.5, 1.45, 1.55) * glint * fine;
}

float3 Render(float2 uv, float2 p)
{
    float t = Time * CtFlow;
    float since = ctSinceBeat();
    float followed = saturate(SongMapped * 2.0);
    float swell = (0.05 + 0.07 * Intensity) * followed;
    float phase = BeatPhase;

    // Shape and facing of the chrome here.
    float e = 0.004;
    float2 q = p * 1.2;
    float h = ctHeight(q, t, swell, phase);
    float hx = ctHeight(q + float2(e, 0.0), t, swell, phase);
    float hy = ctHeight(q + float2(0.0, e), t, swell, phase);
    float3 n = normalize(float3(-(hx - h) / e, -(hy - h) / e, 1.0) * float3(0.95, 0.95, 1.0));

    // Looking down at the sheet through a slightly wide lens, so the reflections bend toward the edges.
    float3 view = normalize(float3(p * 0.22, -1.0));
    float3 r = reflect(view, n);

    // The colours trade places every eight beats, fading over the last beat of each eight (the beat count is
    // wrapped at a multiple of forty so every colour cycle stays whole). The bands themselves only drift.
    float eight = wrap(BeatGlide, 4000.0) / 8.0;
    float swap = floor(eight) + smoothstep(0.875, 1.0, frac(eight));
    float drift = Time * 0.03;

    float3 bands0 = float3(ctBand(0.09), ctBand(0.24), ctBand(0.42));
    float2 bands1 = float2(ctBand(0.6), ctBand(0.78));
    float3 c = ctStudio(r, drift, swap, bands0, bands1);

    // Deep creases and steep sides fall away into a dark plum instead of dimming the colours to mud.
    float crease = smoothstep(-1.0, -0.05, h);
    float facing = n.z;
    float lit = lerp(0.25, 1.0, crease) * lerp(0.55, 1.0, smoothstep(0.1, 0.6, facing));
    c = lerp(float3(0.1, 0.03, 0.24), c, smoothstep(0.12, 0.8, lit));

    // A thin film over the chrome tints the rims of the folds through the rainbow, a little.
    float rim = smoothstep(0.2, 0.65, 1.0 - facing);
    float3 film = hsv2rgb(frac((1.0 - facing) * 2.2 + swap * 0.2 + h * 0.3), 0.6, 1.25);
    c *= lerp(float3(1.0, 1.0, 1.0), film, 0.3 * rim);

    // A gleam of colour races along the folds on each beat, in the colour of the light it passes.
    float across = dot(p, float2(0.86, 0.5)) / (Aspect + 0.6) * 0.5 + 0.5;
    float front = since * 1.5 - 0.35;
    float gleam = exp(-pow((across - front) * 6.5, 2.0)) * (1.0 - since) * (0.35 + 0.65 * BeatSwell);
    c *= 1.0 + gleam * 0.85 * lerp(0.4, 1.0, crease);

    // The whole studio breathes a little with the loudness, never going dark.
    c *= 0.88 + 0.12 * Intensity + 0.1 * BeatSwell;
    return c * 0.82;
}
