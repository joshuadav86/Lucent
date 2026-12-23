// Name: Cairn
// A pile of dark, glassy stones floats over still water with light pouring out of every gap, and the whole pile
// bounces to the music. On each beat the stones land on one another and spring up again from the bottom, so the hop
// runs up the pile; in the air they tip and turn, and the gaps open to let the light flood out. Each gap burns with
// its own part of the music, bass at the water and treble at the top. The water mirrors it all and sends out a ring
// from every landing. Quiet passages leave the pile gently breathing and loud ones send it leaping, a build-up
// squeezes it shut over a white-hot seam of light, and the drop throws it wide open. The two colours of the light
// change every eight beats.
// Family: Ray traced
// Tags: 3D, Colourful, Geometric
// Added: 2026-12-23 12:30

static const int CrStones = 7;
// Each stone's reach from its middle to its sides, half its thickness, and how many sides it has.
static const float CrReach[7] = { 0.56, 0.78, 0.66, 1.02, 0.84, 0.62, 0.44 };
static const float CrThick[7] = { 0.13, 0.15, 0.11, 0.16, 0.12, 0.15, 0.13 };
static const float CrSides[7] = { 6.0, 5.0, 8.0, 6.0, 5.0, 8.0, 5.0 };
static const float CrBevel = 0.055;     // how much of every edge is cut away
static const float CrFar = 40.0;        // further than any ray needs to go

static float3 CrMiddle[7];              // where each stone is just now,
static float3 CrAcross[7];              // and which way its own three directions point
static float3 CrUp[7];
static float3 CrAlong[7];
static float3 CrLamp[7];                // the middle of the light under each stone,
static float3 CrLampSize[7];            // one over its size each way,
static float3 CrLampLight[7];           // and its colour and brightness
static float CrGather;                  // 0..1 through a build-up, for the light,
static float CrSqueeze;                 // and for how far the pile is pressed shut
static float CrBeats;                   // the beats so far, gliding from one to the next
static float CrLively;                  // near 1 while beats are landing, 0 without
static float CrBurst;                   // rises and fades after a drop
static float CrSound;                   // how loud the music is just now, across all its parts
static float3 CrHaze;                   // the colour the lights lend the air

// One part of the music, with the high notes made up to stand level with the low ones.
float crPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, from a broad part of it, answered gently.
float crLoud(float x)
{
    float heard = (crPart(x - 0.05) + crPart(x) + crPart(x + 0.05)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.6 * CrSound) / (0.8 * CrSound + 0.15)));
}

// The colours of the light at the water and at the top of the pile, for colour set `n`.
void crSet(float n, out float3 low, out float3 high)
{
    float pick = wrap(n, 4.0);
    low = float3(0.1, 0.62, 1.5);
    high = float3(1.6, 0.36, 0.08);
    if (pick > 0.5)
    {
        low = float3(0.75, 0.16, 1.5);
        high = float3(1.5, 0.72, 0.1);
    }
    if (pick > 1.5)
    {
        low = float3(0.06, 1.15, 0.72);
        high = float3(1.5, 0.16, 0.62);
    }
    if (pick > 2.5)
    {
        low = float3(1.6, 0.24, 0.14);
        high = float3(0.14, 0.85, 1.3);
    }
}

// Where every stone and every light is just now.
void crPlace()
{
    float3 low0, high0, low1, high1;
    float turn = CrBeats / 8.0;
    crSet(floor(turn), low0, high0);
    crSet(floor(turn) + 1.0, low1, high1);
    float mixed = smoothstep(0.86, 1.0, frac(turn));
    float3 low = lerp(low0, low1, mixed);
    float3 high = lerp(high0, high1, mixed);

    // The gap under each stone. It closes as the stone lands and opens as it flies, each stone a little after the
    // one below. It all runs on the eased beat, which never jumps, so losing or finding the beat can't jolt the
    // pile: with no beats it simply comes to rest.
    float gaps[8];
    float flown[7];
    float heard[7];
    float strength = (0.04 + 0.125 * Intensity) * (1.0 - 0.5 * saturate(CrBurst)) * (0.88 + 0.24 * (0.5 + 0.5 * cos(0.5 * PI * CrBeats)));
    int k;
    [loop]
    for (k = 0; k < CrStones; k++)
    {
        float t = frac(CrBeats - 0.045 * k);
        flown[k] = t;
        heard[k] = crLoud(0.1 + 0.11 * k);
        float arc = pow(t, 1.6);
        float hop = 4.0 * arc * (1.0 - arc) * CrLively;
        float breath = 0.012 * (1.0 + sin(Time * 0.9 - 1.1 * k));
        gaps[k] = (0.03 + breath + strength * hop) * (1.0 - 0.7 * CrSqueeze)
            + CrBurst * (0.09 + 0.03 * sin(2.4 * k + 1.0));
    }
    gaps[0] += 0.05;
    gaps[7] = 0.3;

    CrHaze = 0.0;
    float height = 0.0;
    [loop]
    for (k = 0; k < CrStones; k++)
    {
        // The pile leans like a dancer, once every four beats, and always a little by itself.
        float up = (k + 0.5) / CrStones;
        float2 lean = float2(sin(Time * 0.53 - 0.7 * k), cos(Time * 0.41 - 0.9 * k)) * 0.055;
        lean.x += 0.12 * up * (0.4 + 0.6 * Intensity) * sin(0.5 * PI * CrBeats - 1.6 * up);

        float middle = height + gaps[k] + CrThick[k];
        CrMiddle[k] = float3(lean.x, middle, lean.y);

        // In the air a stone tips, but never so far that it could touch its neighbours.
        float tip = 0.4 * min(gaps[k], gaps[k + 1]) / (CrReach[k] * 1.2);
        float toward = Time * 0.7 + 2.4 * k;
        float3 upward = normalize(float3(cos(toward) * tip, 1.0, sin(toward) * tip));

        // Each turns slowly, every other one the opposite way.
        float way = (k & 1) ? 1.0 : -1.0;
        float spin = way * (0.22 * Time + 1.3 * k);
        float s, c;
        sincos(spin, s, c);
        float3 across = normalize(float3(c, 0.0, s) - upward * dot(float3(c, 0.0, s), upward));
        CrAcross[k] = across;
        CrUp[k] = upward;
        CrAlong[k] = cross(across, upward);

        // The light under it: a flat pool, as thick as the gap and a little more.
        int below = max(k - 1, 0);
        float reach = min(CrReach[k], CrReach[below]) * 0.8;
        float2 under = 0.5 * (lean + CrMiddle[below].xz);
        CrLamp[k] = float3(under.x, height + 0.5 * gaps[k], under.y);
        CrLampSize[k] = 1.0 / float3(reach, 0.018 + 0.34 * gaps[k], reach);

        // A stone's landing squeezes a flush of light out of its gap, over a sixth of a beat and gone by the next.
        float land = smoothstep(0.0, 0.16, flown[k]) * (1.0 - flown[k]) * (1.0 - flown[k]);
        float flush = 1.6 * land * CrLively * (0.35 + 0.65 * Intensity);
        float bright = 0.42 + 1.0 * heard[k] + 0.75 * flush + 1.1 * CrGather + 0.9 * CrBurst;
        CrLampLight[k] = lerp(low, high, smoothstep(0.1, 0.9, k / (CrStones - 1.0))) * bright;
        CrHaze += CrLampLight[k] / CrStones;

        height = middle + CrThick[k];
    }
}

// The light along a ray from o in direction d up to a distance `end`: each lamp is a soft cloud, thick in the
// middle, whose light along a straight line has an exact answer, so there's nothing to step through.
float3 crGlow(float3 o, float3 d, float end)
{
    float3 light = 0.0;
    [loop]
    for (int k = 0; k < CrStones; k++)
    {
        float3 from = o - CrLamp[k];

        // The pool itself.
        float3 a = from * CrLampSize[k];
        float3 b = d * CrLampSize[k];
        float bb = dot(b, b);
        float near = dot(a, b) / bb;
        float rest = max(dot(a, a) + 1.0 - near * near * bb, 1.0);
        float root = sqrt(bb / rest);
        float s0 = near, s1 = near + end;
        float pool = (s1 / (bb * s1 * s1 + rest) - s0 / (bb * s0 * s0 + rest)
            + atan2(end * root, 1.0 + s0 * s1 * root * root) / (rest * root)) / (2.0 * rest);

        // The halo round it.
        near = dot(from, d);
        rest = dot(from, from) - near * near + 0.16;
        root = 1.0 / sqrt(rest);
        s0 = near;
        s1 = near + end;
        float halo = (s1 / (s1 * s1 + rest) - s0 / (s0 * s0 + rest)
            + atan2(end * root, 1.0 + s0 * s1 * root * root) * root) / (2.0 * rest);

        light += CrLampLight[k] * (1.9 * pool + 0.019 * halo);
    }
    return light;
}

// Where a ray first meets the pile: the distance, or CrFar for a miss. `edge` turns true close to an outline.
float crMeet(float3 o, float3 d, float grain, out float3 normal, out int which, inout bool edge)
{
    float nearest = CrFar;
    normal = float3(0.0, 1.0, 0.0);
    which = -1;
    [loop]
    for (int k = 0; k < CrStones; k++)
    {
        // Pass over a stone the ray comes nowhere near.
        float3 from = o - CrMiddle[k];
        float along = dot(from, d);
        float size = CrReach[k] * 1.26 + 0.05;
        if (dot(from, from) - along * along > size * size)
            continue;

        float3 a = float3(dot(from, CrAcross[k]), dot(from, CrUp[k]), dot(from, CrAlong[k]));
        float3 b = float3(dot(d, CrAcross[k]), dot(d, CrUp[k]), dot(d, CrAlong[k]));

        // Clip the ray by the top and bottom, then by each side and the bevels above and below it.
        float flat = abs(b.y) < 1e-5 ? 1e-5 : b.y;
        float enter = (-sign(flat) * CrThick[k] - a.y) / flat;
        float leave = (sign(flat) * CrThick[k] - a.y) / flat;
        float3 face = float3(0.0, -sign(flat), 0.0);
        float margin = 5.0 * grain * max(-along, 1.0);
        float turnS, turnC;
        sincos(2.0 * PI / CrSides[k], turnS, turnC);
        float2 side = float2(1.0, 0.0);
        float bevel = (CrReach[k] + CrThick[k] - CrBevel) * 0.70711;
        [loop]
        for (float j = 0.0; j < CrSides[k]; j += 1.0)
        {
            if (enter - leave > margin)
                break;
            float c = side.x, s = side.y;
            side = float2(c * turnC - s * turnS, s * turnC + c * turnS);
            [unroll]
            for (int m = -1; m <= 1; m++)
            {
                float3 n = m == 0 ? float3(c, 0.0, s) : float3(c * 0.70711, m * 0.70711, s * 0.70711);
                float room = (m == 0 ? CrReach[k] : bevel) - dot(n, a);
                float pace = dot(n, b);
                pace = abs(pace) < 1e-5 ? 1e-5 : pace;
                float t = room / pace;
                if (pace < 0.0)
                {
                    if (t > enter)
                    {
                        enter = t;
                        face = n;
                    }
                }
                else
                    leave = min(leave, t);
            }
        }

        if (abs(leave - enter) < margin)
            edge = true;
        if (enter < leave && enter > 0.0 && enter < nearest)
        {
            nearest = enter;
            normal = face.x * CrAcross[k] + face.y * CrUp[k] + face.z * CrAlong[k];
            which = k;
        }
    }
    return nearest;
}

// The dusk behind it all.
float3 crDusk(float3 d)
{
    float rise = abs(d.y);
    float3 dusk = lerp(float3(0.075, 0.085, 0.125), float3(0.018, 0.02, 0.042), smoothstep(0.0, 0.6, rise));
    return dusk + CrHaze * 0.035 * exp(-5.0 * rise);
}

// The colour of the stone met at `at`.
float3 crStone(float3 at, float3 d, float3 n, int k)
{
    // The two lights beside it, above and below, spilling round its edge.
    float3 light = 0.0;
    float2 out2 = at.xz - CrMiddle[k].xz;
    float away = length(out2);
    float2 outward = out2 / max(away, 1e-3);
    float spill = away + 0.12 * smoothstep(0.7, 1.0, away / CrReach[k]);
    [unroll]
    for (int i = 0; i < 2; i++)
    {
        int g = min(k + i, CrStones - 1);
        if (k + i < CrStones)
        {
            float3 lamp = float3(CrMiddle[k].xz + outward * spill, CrLamp[g].y).xzy;
            float3 toward = lamp - at;
            float dd = dot(toward, toward);
            float facing = saturate(0.25 + 0.75 * dot(n, toward) / sqrt(dd + 1e-4));
            light += CrLampLight[g] * facing * 0.0011 / (0.0016 + dd * (1.0 + 9.0 * dd));
        }
    }

    // Glassy black: it takes a little of that light, and mirrors the dusk and the lights past its edge.
    float3 bounce = reflect(d, n);
    float shine = 0.07 + 0.93 * pow(1.0 - saturate(-dot(d, n)), 5.0);
    float3 mirrored = crDusk(bounce) * 1.5 + crGlow(at + n * 0.01, bounce, CrFar) * 0.45;
    float key = saturate(dot(n, normalize(float3(-0.5, 0.7, -0.5))));
    float3 stone = float3(0.01, 0.011, 0.017) + float3(0.045, 0.05, 0.075) * key * key;

    float gleam = pow(saturate(dot(bounce, normalize(float3(-0.45, 0.75, -0.35)))), 24.0);
    stone += (float3(0.16, 0.18, 0.24) + CrHaze * 0.12) * gleam;
    return stone + light * 0.5 + min(mirrored, 3.0) * shine;
}

// Everything a ray sees above the water.
float3 crAbove(float3 o, float3 d, float end, float grain, inout bool edge, out bool met)
{
    float3 n;
    int k;
    float t = crMeet(o, d, grain, n, k, edge);
    met = k >= 0 && t < end;
    float3 colour = met ? crStone(o + d * t, d, n, k) : 0.0;
    return colour + crGlow(o, d, min(t, end)) * (met ? 0.55 : 1.0);
}

// The colour along one ray from the camera.
float3 crLook(float3 o, float3 d, float grain, inout bool edge)
{
    float end = d.y < -1e-4 ? -o.y / d.y : CrFar;
    end = min(end, CrFar);
    bool met;
    float3 colour = crAbove(o, d, end, grain, edge, met);
    if (met)
        return colour;
    if (d.y >= -1e-4 || end >= CrFar)
        return colour + crDusk(d);

    // The water: a mirror, with a ring running out from under the pile on every beat and a slow swell of its own.
    float2 at = (o + d * end).xz;
    float r = length(at);
    float calm = saturate(1.4 - 0.09 * end);
    float ring = cos(2.0 * PI * (r * 0.95 - CrBeats)) * CrLively * exp(-0.42 * r) * smoothstep(0.1, 0.8, r);
    float2 slope = at / max(r, 1e-3) * ring * 0.075 * (0.3 + 0.7 * Intensity);
    slope += 0.007 * float2(sin(at.x * 3.1 + at.y * 1.7 + Time * 0.9) + sin(at.y * 5.3 - Time * 1.2),
        sin(at.y * 3.7 - at.x * 1.3 + Time * 0.8) + sin(at.x * 4.7 + Time * 1.1));
    float3 n = normalize(float3(-slope.x * calm, 1.0, -slope.y * calm));
    float3 up = reflect(d, n);
    up.y = max(up.y, 0.002);
    up = normalize(up);
    float shine = 0.38 + 0.62 * pow(1.0 - saturate(-dot(d, n)), 4.0);
    bool ignored = false;
    float3 seen = crAbove(float3(at.x, 0.0, at.y), up, CrFar, grain, ignored, met);
    if (!met)
        seen += crDusk(up);
    seen = seen * shine * float3(0.8, 0.88, 1.0) + float3(0.003, 0.006, 0.012);

    // The ring's crest catches the light of the lowest gap, and far off the water melts into the dusk.
    float crest = max(ring, 0.0);
    seen += CrLampLight[0] * crest * crest * crest * 0.35 * (0.3 + 0.7 * Intensity);
    return colour + lerp(seen, crDusk(d), smoothstep(9.0, 36.0, end));
}

float3 Render(float2 uv, float2 p)
{
    CrSound = (crPart(0.1) + crPart(0.3) + crPart(0.5) + crPart(0.7)) / 4.0;

    // The beats so far, eased, kept small so the numbers stay fine after hours, and whether beats are landing now.
    CrBeats = wrap(BeatGlide, 32.0);
    CrLively = saturate(2.5 * BeatSwell);

    // Music followed by ear shows its build-ups and drops at half strength, and may only find out at the drop that
    // it was a build-up: there the build-up shows in the light alone and leaves the stones be.
    float known = SongMapped > 0.75 ? 1.0 : 0.0;
    float pulse = saturate(DropPulse / (known > 0.5 ? 1.0 : 0.5));
    float since = -log(max(pulse, 0.002)) / 1.5;
    float dropped = pulse > 0.003 ? 1.0 : 0.0;

    // At the drop the squeezed pile lets go over a third of a second, flies open, and slowly settles.
    float letGo = dropped * (1.0 - smoothstep(0.0, 0.35, since));
    CrGather = max(smoothstep(0.0, 1.0, BuildUp), letGo * (0.5 + 0.5 * known));
    CrSqueeze = CrGather * known;
    CrBurst = dropped * smoothstep(0.0, 0.45, since) * exp(-0.6 * since) * (1.0 - smoothstep(2.8, 3.8, since));
    crPlace();

    // A still camera, just above the water.
    float3 eye = float3(0.0, 1.75, -6.6);
    float3 target = float3(0.0, 1.2, 0.0);
    float zoom = 2.6;
    float grain = pixelSize() / zoom;
    bool edge = false;
    float2 view = float2(p.x, -p.y);
    float3 colour = crLook(eye, cameraRay(eye, target, view, zoom, 0.0), grain, edge);

    // Along the stones' outlines, look three times more to smooth them.
    if (edge && Quality > 0.5)
    {
        float w = 2.0 / Resolution.y;
        [loop]
        for (int i = 0; i < 3; i++)
        {
            float2 nudge = i == 0 ? float2(0.33, 0.17) : (i == 1 ? float2(-0.17, 0.33) : float2(-0.33, -0.33));
            bool ignored = false;
            float3 more = crLook(eye, cameraRay(eye, target, view + nudge * w, zoom, 0.0), grain, ignored);
            colour += more;
        }
        colour *= 0.25;
    }
    return colour;
}
