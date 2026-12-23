// Name: Spinel
// A swarm of cut gems hangs in its own light, and unseen mirrors turn among them, so the swarm keeps
// re-forming: a ring, a crown, a butterfly, a cage, a ball. Every gem burns at its edges, ice blue in the
// middle of the swarm and through violet to hot pink at the rim. The gems nearest the heart glow with the bass
// and the outermost with the treble, a shell of light runs out through the swarm on every beat, and the whole
// swarm swells and bends with it. A build-up draws it into a tight bright knot and the drop throws it wide open.
// The colours turn every eight beats. No gem ever touches another: one that drifts up to a mirror shrinks away to
// nothing there, and grows again on the other side.
// Family: Ray traced
// Tags: 3D, Colourful, Geometric, Symmetry
// Added: 2026-12-23 12:30

static const int SpGems = 7;            // gems before the mirrors multiply them
static const float SpAway = 6.6;        // how far off the swarm hangs
static const float SpBound = 4.1;       // nothing glows farther out than this
static const float SpGem = 0.24;        // a full-grown gem, from its middle to its tip

static float3x3 SpTurn;                 // how the swarm's eight wings are turned just now,
static float3 SpShift;                  // and how far each stands out from the middle
static float3x3 SpSpin;                 // how the gems are turned just now
static float3 SpAt[SpGems];             // where each gem sits in its half-wing, already spun
static float SpSize[SpGems];            // how big it is just now
static float SpGlow[SpGems];            // and how brightly it burns

static float SpExtent;                  // how far out the swarm would reach at rest
static float SpSound;                   // how loud the music is just now, across all its parts
static float SpShell;                   // how far out the beat's shell of light has got
static float SpShellLight;              // and how bright it still is
static float SpGather;                  // 0..1 as a build-up draws the swarm in
static float SpHush;                    // 1 at the drop, fading as the knot lets go
static float SpBurst;                   // rises and fades after a drop
static float3 SpCore;                   // the colours just now: the heart of the swarm,
static float3 SpBody;                   // the middle,
static float3 SpRim;                    // and the outside

// One part of the music, with the high notes made up to stand level with the low ones.
float spPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, answered gently.
float spLoud(float x)
{
    float heard = (spPart(x - 0.04) + spPart(x) + spPart(x + 0.04)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.6 * SpSound) / (0.8 * SpSound + 0.15)));
}

// The three colours of colour set `n`.
void spSet(float n, out float3 core, out float3 body, out float3 rim)
{
    float pick = wrap(n, 4.0);
    core = float3(0.25, 0.75, 1.5);
    body = float3(0.5, 0.2, 1.5);
    rim = float3(1.4, 0.16, 1.1);
    if (pick > 0.5)
    {
        core = float3(1.5, 0.75, 0.25);
        body = float3(1.45, 0.2, 0.45);
        rim = float3(0.6, 0.12, 1.4);
    }
    if (pick > 1.5)
    {
        core = float3(0.35, 1.4, 0.95);
        body = float3(0.1, 0.55, 1.5);
        rim = float3(0.55, 0.16, 1.5);
    }
    if (pick > 2.5)
    {
        core = float3(1.4, 0.4, 0.95);
        body = float3(0.75, 0.16, 1.4);
        rim = float3(0.12, 0.5, 1.5);
    }
}

float3x3 spRotation(float3 angles)
{
    float3 s, c;
    sincos(float3(wrap(angles.x, 2.0 * PI), wrap(angles.y, 2.0 * PI), wrap(angles.z, 2.0 * PI)), s, c);
    float3x3 x = float3x3(1.0, 0.0, 0.0, 0.0, c.x, -s.x, 0.0, s.x, c.x);
    float3x3 y = float3x3(c.y, 0.0, s.y, 0.0, 1.0, 0.0, -s.y, 0.0, c.y);
    float3x3 z = float3x3(c.z, -s.z, 0.0, s.z, c.z, 0.0, 0.0, 0.0, 1.0);
    return mul(z, mul(y, x));
}

// Sets the mirrors and hangs the gems among them. Three still mirrors make eight wings of one, and two more,
// turning, make four of each gem within a wing. A gem can only be as big as the room it has: half-way to the
// next gem, or up to the nearest mirror that any of its four images comes near, so none ever touches another.
void spPlace()
{
    float open = (1.0 - 0.38 * SpGather) * (1.0 + 0.15 * SpBurst) * (1.0 + 0.045 * BeatSwell);
    float t = Time;

    SpTurn = spRotation(float3(0.13 * t, 0.17 * t + 0.05 * BeatSwell, 0.4 * sin(0.11 * t)));
    float3 rest = 1.02 + 0.32 * float3(sin(0.13 * t), sin(0.17 * t + 2.0), sin(0.11 * t + 4.0));
    SpShift = open * rest;
    SpExtent = length(rest) + 1.15;
    SpSpin = spRotation(float3(0.5 + 0.31 * t, 0.43 * t, 0.15 * BeatSwell));

    // The gems lie along a bending arc, well clear of the two turning mirrors.
    float room[SpGems];
    float3 at[SpGems];
    [unroll]
    for (int k = 0; k < SpGems; k++)
    {
        float u = k / (SpGems - 1.0);
        float around = 0.8 + 0.9 * sin(0.11 * t) + u * (1.1 + 1.1 * sin(0.083 * t + 1.0)) + 0.09 * BeatSwell;
        float reach = 0.3 + 0.85 * u;
        float3 q = float3(reach * cos(around), 0.85 * sin(0.097 * t + 2.3 * u), reach * sin(around));
        q.xz = sqrt(q.xz * q.xz + 0.04);
        q *= open;
        at[k] = q;

        float clear = min(q.x, q.z);
        [unroll]
        for (int i = 0; i < 4; i++)
        {
            float3 image = abs(mul(q * float3(i < 2 ? 1.0 : -1.0, 1.0, i % 2 == 0 ? 1.0 : -1.0), SpTurn) + SpShift);
            clear = min(clear, min(image.x, min(image.y, image.z)));
        }
        room[k] = clear;
    }

    [unroll]
    for (int a = 0; a < SpGems; a++)
    {
        float clear = room[a];
        [unroll]
        for (int b = 0; b < SpGems; b++)
        {
            if (b != a)
                clear = min(clear, 0.5 * length(at[a] - at[b]));
        }
        float full = SpGem * (1.0 - 0.3 * SpGather);
        SpSize[a] = full * (1.0 - exp(-0.92 * clear / full));
        SpAt[a] = mul(SpSpin, at[a]);
        float u = a / (SpGems - 1.0);
        SpGlow[a] = saturate(SpSize[a] / full * 2.2) * (1.0 - 0.5 * SpHush)
            * (0.48 + 0.78 * spLoud(0.1 + 0.62 * u) + 0.4 * SpBurst);
    }
}

// How far p is from the nearest gem. light gathers how strongly the gems burn there.
float spNear(float3 p, out float light)
{
    p = mul(SpTurn, abs(p) - SpShift);
    p.xz = abs(p.xz);
    p = mul(SpSpin, p);

    float nearest = 10.0;
    light = 0.0;
    [unroll]
    for (int k = 0; k < SpGems; k++)
    {
        // A stretched octahedron, spinel's own shape.
        float3 q = abs(p - SpAt[k]);
        float d = (q.x + q.z + 0.78 * q.y - 0.78 * SpSize[k]) * 0.618;
        d = SpSize[k] > 0.004 ? d : 10.0;
        nearest = min(nearest, d);
        float e = max(d, 0.0) + 0.012;
        light += SpGlow[k] / (e * e + 0.0006);
    }
    return nearest;
}

// Which way the face of the nearest gem looks at p: fold p in, pick the gem, and unfold its face again.
float3 spNormal(float3 p)
{
    float3 wing = p < 0.0 ? -1.0 : 1.0;
    p = mul(SpTurn, p * wing - SpShift);
    float3 image = float3(p.x < 0.0 ? -1.0 : 1.0, 1.0, p.z < 0.0 ? -1.0 : 1.0);
    p = mul(SpSpin, p * image);

    float nearest = 10.0;
    float3 from = 0.0;
    [unroll]
    for (int k = 0; k < SpGems; k++)
    {
        float3 q = p - SpAt[k];
        float d = abs(q.x) + abs(q.z) + 0.78 * abs(q.y) - 0.78 * SpSize[k];
        if (SpSize[k] > 0.004 && d < nearest)
        {
            nearest = d;
            from = q;
        }
    }

    float3 n = mul((from < 0.0 ? -1.0 : 1.0) * float3(1.0, 0.78, 1.0) * 0.618, SpSpin);
    return mul(n * image, SpTurn) * wing;
}

// The swarm's colour at a distance r from its middle.
float3 spTint(float r)
{
    float3 inner = lerp(SpCore, SpBody, smoothstep(0.5, 1.5, r));
    return lerp(inner, SpRim, smoothstep(1.5, 2.7, r));
}

// The colour of a gem's face at p, seen along d.
float3 spFace(float3 p, float3 d)
{
    float3 n = spNormal(p);
    float r = length(p);
    float3 tint = spTint(r);
    float toHeart = saturate(0.5 - 0.5 * dot(n, p / max(r, 0.01)));
    float facing = saturate(-dot(n, d));
    float sky = saturate(0.5 + 0.5 * dot(reflect(d, n), normalize(float3(-0.4, 0.8, -0.45))));
    float3 colour = SpBody * (0.05 + 0.10 * facing) + tint * 0.28 * toHeart * toHeart;
    colour += lerp(tint, 1.0, 0.3) * 0.75 * pow(sky, 14.0);
    colour += tint * 0.5 * pow(1.0 - facing, 3.0);
    return colour;
}

float3 Render(float2 uv, float2 p)
{
    // The music.
    SpSound = (spPart(0.1) + spPart(0.3) + spPart(0.5) + spPart(0.7)) / 4.0;
    float since = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    SpShell = 0.4 + 3.0 * since;
    SpShellLight = smoothstep(0.0, 0.12, since) * (1.0 - since);

    // At the drop the knot lets go over a third of a second, flies open, and slowly settles. A drop heard live
    // comes at half strength and out of nowhere, so only a mapped song draws the swarm in before it.
    float mapped = SongMapped > 0.75 ? 1.0 : 0.0;
    float sinceDrop = -log(max(saturate(DropPulse * (2.0 - mapped)), 0.002)) / 1.5;
    float dropped = DropPulse > 0.003 ? 1.0 : 0.0;
    SpHush = mapped * dropped * (1.0 - smoothstep(0.0, 0.35, sinceDrop));
    SpGather = max(mapped * smoothstep(0.0, 1.0, BuildUp), SpHush);
    SpBurst = dropped * smoothstep(0.0, 0.45, sinceDrop) * exp(-0.6 * sinceDrop) * smoothstep(3.8, 2.8, sinceDrop);

    // The colours turn every eight beats, over about a beat.
    float turn = BeatGlide / 8.0;
    float3 core0, body0, rim0, core1, body1, rim1;
    spSet(floor(turn), core0, body0, rim0);
    spSet(floor(turn) + 1.0, core1, body1, rim1);
    float mix = smoothstep(0.86, 1.0, frac(turn));
    SpCore = lerp(core0, core1, mix);
    SpBody = lerp(body0, body1, mix);
    SpRim = lerp(rim0, rim1, mix);

    spPlace();

    // The swarm turns slowly in front of a still camera.
    float3x3 view = spRotation(float3(0.45 * sin(0.07 * Time), 0.1 * Time, 0.0));
    float3 origin = mul(view, float3(0.0, 0.0, -SpAway));
    float zoom = 2.45 * pow(2.95 / SpExtent, 0.7);      // small figures are brought nearer
    float3 d = mul(view, normalize(float3(p.x, -p.y, zoom)));
    float pixel = pixelSize() / zoom;

    float3 ground = SpRim * 0.05 * exp(-0.22 * dot(p, p)) + SpBody * 0.014;

    // Only the ball the swarm hangs in needs walking.
    float b = dot(origin, d);
    float inside = b * b - dot(origin, origin) + SpBound * SpBound;
    if (inside <= 0.0)
        return ground;
    float reach = sqrt(inside);
    float s = -b - reach;
    float end = -b + reach;

    float3 light = 0.0;
    float3 lightAtEdge = 0.0;
    float edge = 0.0;                   // how much of the pixel the first gem it grazes covers,
    float edgeAt = 0.0;                 // and where
    float before = 10.0;
    float hit = 0.0;
    int steps = qualitySteps(64);

    [loop]
    for (int i = 0; i < steps; i++)
    {
        float3 q = origin + d * s;
        float burn;
        float near = spNear(q, burn);
        float wide = pixel * s;
        if (near < 0.15 * wide)
        {
            hit = 1.0;
            break;
        }
        if (edge == 0.0 && near > before && before < wide)
        {
            edge = 1.0 - before / wide;
            edgeAt = s;
            lightAtEdge = light;
        }
        before = near;

        float step_ = clamp(near * 0.85, 0.6 * wide, 0.22 * max(surfacePrecision(), 1.0));
        float r = length(q);
        float shell = (r - SpShell) / 0.38;
        float lit = 1.0 + 2.8 * SpShellLight * smoothstep(0.0, 1.2, r) * exp(-shell * shell);
        float fade = saturate((SpBound - r) * 1.2);
        light += spTint(r) * (burn * lit * fade * step_ * 0.0115);
        s += step_;
        if (s > end)
            break;
    }

    // Where the light piles up it keeps its colour instead of burning out to white.
    lightAtEdge /= 1.0 + 0.23 * max(lightAtEdge.r, max(lightAtEdge.g, lightAtEdge.b));
    float3 colour = light / (1.0 + 0.23 * max(light.r, max(light.g, light.b)));
    if (hit > 0.5)
        colour += spFace(origin + d * s, d);
    else
        colour += ground;
    if (edge > 0.0)
        colour = lerp(colour, lightAtEdge + spFace(origin + d * edgeAt, d), edge);
    return colour;
}
