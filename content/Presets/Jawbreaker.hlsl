// Name: Jawbreaker
// A handful of glossy boiled sweets, striped inside like jawbreakers, roll round each other, melt together, and pull
// apart again. Rings of coloured tiles pour out of them, each with one raised button on it: tiny and crowded against
// the sweets, and joining four into one as they drift outward, until they are as big as your hand at the edges. The
// music runs outward too: the innermost tiles and the sweets' stripes light with the bass and the outermost with the
// treble, and every beat sends a ring of swollen, shining buttons out from the sweets. A build-up draws the sweets
// into one, the drop throws them apart, and every eight beats new colours spread outward from the middle.
// Family: Geometric
// Tags: Colourful, 3D, Geometric
// Added: 2026-12-23 12:30

// How the tiles stay square and never tear. Take a pixel as a complex number z, multiply together its offsets from
// every sweet, and take the logarithm: the real part climbs steadily outward from the sweets (it is their shared
// outline at 0), the imaginary part counts round them, and the two always cross at right angles. A square grid drawn
// in those two numbers wraps the sweets in rings of nearly square tiles however they move, and because each trip
// round a sweet is a whole number of tiles, there is no seam anywhere.

static const int JbSweets = 5;
static const float JbRound = 8.0;       // the largest tiles that fit once round a single sweet
static const int JbFinest = 3;          // how many times a tile can divide on its way in
static const float JbSpread = 1.7;      // how far into the pattern (in tiles) the largest tiles start dividing

static float2 JbAt[5];                  // where the sweets are
static float JbSound;                   // how loud the music is just now, across all its parts
static float JbSince;                   // 0..1 through the current beat

float2 jbTimes(float2 a, float2 b)
{
    return float2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x);
}

float2 jbOver(float2 a, float2 b)
{
    return float2(a.x * b.x + a.y * b.y, a.y * b.x - a.x * b.y) / max(dot(b, b), 1e-12);
}

// A number 0..1 for a tile. Its numbers are whole, so it never speckles.
float jbPick(float3 id)
{
    uint3 q = (uint3)(int3)id;
    uint h = q.x * 73856093u ^ q.y * 19349663u ^ q.z * 83492791u;
    h = (h ^ (h >> 13)) * 1274126177u;
    h = h ^ (h >> 16);
    return (h & 0xffffu) / 65535.0;
}

// One part of the music, with the high notes made up to stand level with the low ones.
float jbPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, from a broad part of it, answered gently.
float jbLoud(float x)
{
    float heard = (jbPart(x - 0.04) + jbPart(x) + jbPart(x + 0.04)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.6 * JbSound) / (0.8 * JbSound + 0.15)));
}

// Colour `i` (0 to 7) of colour set `n`. Neighbouring tiles take turns between the first four and the last four, and a
// button takes its colour from the four its tile doesn't.
float3 jbColour(float i, float n)
{
    static const float3 Sets[24] =
    {
        float3(0.07, 0.03, 0.14), float3(1.30, 0.05, 0.75), float3(0.36, 0.08, 0.95), float3(0.10, 0.75, 0.68),
        float3(0.62, 1.20, 0.10), float3(0.95, 0.92, 0.80), float3(1.35, 0.38, 0.05), float3(0.30, 0.34, 0.42),

        float3(0.02, 0.06, 0.13), float3(0.05, 0.55, 1.30), float3(1.25, 0.10, 0.18), float3(0.25, 0.20, 0.50),
        float3(1.35, 0.85, 0.05), float3(0.75, 0.95, 0.95), float3(0.05, 0.85, 0.45), float3(1.25, 0.42, 0.62),

        float3(0.10, 0.03, 0.04), float3(1.30, 0.16, 0.10), float3(0.75, 0.10, 1.05), float3(0.40, 0.24, 0.26),
        float3(0.08, 0.90, 0.95), float3(1.30, 0.70, 0.08), float3(1.00, 0.85, 0.80), float3(0.35, 0.95, 0.25)
    };
    return Sets[(int)(wrap(n, 3.0) * 8.0 + wrap(floor(i), 8.0) + 0.5)];
}

// Colour `i` at a place `away` from the sweets: a new set spreads outward every eight beats.
float3 jbTint(float i, float away)
{
    float turn = max(wrap(BeatGlide, 240.0) - 0.35 * away, 0.0) / 8.0;
    float n = floor(turn);
    float3 now = jbColour(i, n);
    float fresh = smoothstep(0.0, 0.1, frac(turn));
    return fresh >= 1.0 ? now : lerp(jbColour(i, n + 2.0), now, fresh);
}

// The light at a place `away` from the sweets: the music there, and the beat's ring passing.
float2 jbLight(float away)
{
    float heard = jbLoud(lerp(0.1, 0.74, saturate(away / 6.5)));
    float ran = away - 9.5 * JbSince + 1.5;       // it sets out from inside the sweets, so it never blinks on
    float ring = exp(-ran * ran * 0.9) * (1.0 - 0.5 * JbSince) * lerp(0.6, 1.0, Intensity);
    ring *= smoothstep(0.0, 0.3, JbSince) * smoothstep(1.0, 0.75, JbSince);
    return float2(heard, ring);
}

struct JbTile
{
    float2 middle;      // its middle, in largest tiles
    float side;         // its side
    float3 ground;      // its colour
    float3 button;      // its button's colour
    float away;         // how far its middle is from the sweets
};

// The tile of side 1/2^depth that holds g.
JbTile jbTile(float2 g, int depth, float edge)
{
    JbTile t;
    float many = exp2((float)depth);
    float2 id = floor(g * many);
    t.side = 1.0 / many;
    t.middle = (id + 0.5) * t.side;
    t.away = t.middle.x - edge;
    float3 name = float3(wrap(id.x, 64.0 * many), wrap(id.y, JbRound * many), depth);
    float side = 4.0 * wrap(id.x + id.y, 2.0);
    float a = side + floor(jbPick(name) * 3.999);
    float b = 4.0 - side + floor(jbPick(name + float3(7.0, 3.0, 11.0)) * 3.999);
    t.ground = jbTint(a, t.away);
    t.button = jbTint(b, t.away);
    return t;
}

float3 Render(float2 uv, float2 p)
{
    // The music.
    JbSound = (jbPart(0.1) + jbPart(0.3) + jbPart(0.5) + jbPart(0.7)) / 4.0;
    JbSince = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);

    // At the drop the gathered sweets let go over a second or so, fly wide, and drift back over the next few. Music
    // followed by ear shows its drops at half strength, and loses its build-up the moment the drop lands, so the
    // sweets only gather for a song that's been worked out ahead.
    float mapped = SongMapped > 0.75 ? 1.0 : 0.0;
    float drop = DropPulse / lerp(0.5, 1.0, mapped);
    float sinceDrop = -log(clamp(drop, 0.002, 1.0)) / 1.5;
    float dropped = drop > 0.003 ? 1.0 : 0.0;
    float gather = mapped * max(smoothstep(0.0, 1.0, BuildUp), dropped * (1.0 - smoothstep(0.0, 1.1, sinceDrop)));
    float burst = dropped * smoothstep(0.0, 1.1, sinceDrop) * smoothstep(3.8, 1.4, sinceDrop);

    // The sweets go round in a loose ring, each wandering in and out on its own.
    float wide = lerp(1.0, 0.3, gather) + 0.25 * burst;
    float shape = 0.0;
    int i, j;
    [loop]
    for (i = 0; i < JbSweets; i++)
    {
        float k = i;
        float turn = k * 2.0 * PI / JbSweets + Time * 0.13 + 0.45 * sin(Time * (0.29 + 0.037 * k) + k * 2.6);
        float reach = 0.6 + 0.24 * sin(Time * (0.23 + 0.031 * k) + k * 2.1);
        float2 at = reach * float2(cos(turn), sin(turn));
        at += 0.05 * float2(sin(Time * 1.7 + k * 0.9), cos(Time * 1.7 + k * 0.9));
        JbAt[i] = at * wide * float2(1.45, 1.0);
    }

    // Their usual size, kept the same however crowded they are.
    [loop]
    for (i = 1; i < JbSweets; i++)
    {
        [loop]
        for (j = 0; j < i; j++)
            shape += log(length(JbAt[i] - JbAt[j]) + 0.05);
    }
    shape *= 2.0 / JbSweets;
    float size = 0.105 + 0.016 * BeatSwell;
    float swell = log(size / 0.105);        // the beat swells the sweets over the tiles without shifting the tiles
    float outline = shape + log(size);

    // The product of the offsets, and how its logarithm changes across the screen.
    float2 product = float2(1.0, 0.0);
    float2 slope = 0.0;
    [loop]
    for (i = 0; i < JbSweets; i++)
    {
        float2 from = p - JbAt[i];
        product = jbTimes(product, from);
        slope += jbOver(float2(1.0, 0.0), from);
    }
    float away = 0.5 * log(max(dot(product, product), 1e-20)) - outline;
    float steep = max(length(slope), 1e-4);
    float pixel = pixelSize();

    float3 sun = normalize(float3(-0.45, -0.6, 0.75));
    float3 halfway = normalize(sun + float3(0.0, 0.0, 1.0));
    float3 colour;

    // The tiles.
    {
        float scale = JbRound / (2.0 * PI);
        float flow = wrap(Time * 0.21 + BeatGlide * 0.025, 64.0);
        float twist = wrap(Time * 0.05, JbRound);
        float2 g = float2((away + swell) * scale - flow, atan2(product.y, product.x) * scale + twist);
        float edge = swell * scale - flow;
        float blur = pixel * steep * scale;

        // Find the tile here: large ones divide as they near the sweets.
        int depth = 0;
        float split = 0.0;
        [loop]
        for (; depth < JbFinest; depth++)
        {
            float side = exp2(-(float)depth);
            float middle = (floor(g.x / side) + 0.5) * side - edge;
            split = 1.0 - smoothstep(JbSpread * side, 1.55 * JbSpread * side, middle);
            if (split < 1.0)
                break;
        }
        if (depth == JbFinest)
            split = 0.0;

        JbTile t = jbTile(g, depth, edge);
        float2 heart = t.middle;
        float radius = t.side * 0.3;
        if (split > 0.0)
        {
            // Part way: four small tiles, their buttons drawing together into one.
            JbTile s = jbTile(g, depth + 1, edge);
            t.away = lerp(t.away, s.away, split);
            heart = lerp(t.middle, s.middle, split);
            radius = lerp(radius, s.side * 0.3, split);
            t.ground = lerp(t.ground, s.ground, smoothstep(0.5, 1.0, split));
            t.button = lerp(t.button, s.button, smoothstep(0.5, 1.0, split));
        }

        float2 light = jbLight(t.away / scale);
        radius *= 0.84 + 0.1 * Intensity + 0.52 * light.y;

        // The button: a shallow dome on the tile, lit from the upper left, with a soft shadow.
        float2 off = (g - heart) / radius;
        float r = length(off);
        float2 up = jbOver(float2(1.0, 0.0), slope) * steep;      // which way on the screen the pattern's "outward" runs
        float2 lean = jbTimes(off, up);
        float sloped = smoothstep(0.0, 1.0, steep);               // it has no direction between two sweets, so lie flat there
        float3 facing = normalize(float3(lean * smoothstep(0.35, 1.0, r) * 0.9 * sloped, 1.0));
        float lit = 0.35 + 0.65 * saturate(dot(facing, sun)) / 0.75;
        float shine = pow(saturate(dot(facing, halfway)), 40.0) * smoothstep(0.35, 0.8, r);
        float on = smoothstep(0.5, -0.5, (r - 1.0) * radius / blur);

        float shade = 1.0 - 0.45 * smoothstep(1.45, 0.8, length(lean - sloped * float2(0.22, 0.3)));
        float3 ground = t.ground * (0.56 + 0.16 * Intensity + 0.1 * light.x + 0.2 * light.y) * shade;
        // A hairline groove round every tile, always about a pixel and a half wide, opening as a tile divides.
        float2 bounds = t.side * 0.5 - abs(g - t.middle);
        float2 inner = abs(g - t.middle);
        float groove = smoothstep(1.6, 0.4, min(bounds.x, bounds.y) / blur);
        groove = max(groove, smoothstep(1.6, 0.4, min(inner.x, inner.y) / blur) * smoothstep(0.5, 1.0, split));
        ground *= 1.0 - 0.6 * groove * saturate(0.12 * t.side * (1.0 - 0.5 * split) / blur);

        float3 button = t.button * (0.6 + 0.16 * Intensity + 0.45 * light.x + 0.5 * light.y) * lit + shine * 0.35;
        colour = lerp(ground, button, on);

        // Too small to see, the tiles settle into one deep colour instead of glittering.
        float small = t.side * (1.0 - 0.5 * split) / blur;
        colour = lerp(jbTint(2.0, 0.0) * 0.35, colour, smoothstep(2.0, 5.5, small));

        // The tiles sink into shadow against the sweets.
        colour *= 0.35 + 0.65 * smoothstep(0.0, 1.3, away);
    }

    // The sweets.
    float rim = away / (steep * pixel);
    if (rim < 1.0)
    {
        float full = min(exp(away), 1.0);
        float high = sqrt(max(1.0 - full * full, 1e-4));
        float2 tilt = float2(slope.x, -slope.y) * full * full * size;
        float3 facing = normalize(float3(tilt, high));

        // Stripes round every heart, drifting outward.
        float across = -2.6 * log(full + 0.1) + Time * 0.45 + BeatGlide * 0.055;
        float change = 2.6 * full * steep / (full + 0.1) * pixel;
        float n = floor(across);
        float f = frac(across);
        float deep = (1.0 - high) * -1.5;
        float3 a = jbTint(wrap(n * 3.0, 8.0), deep);
        float3 b = jbTint(wrap(n * 3.0 + 3.0, 8.0), deep);
        float3 stripe = lerp(a, b, smoothstep(1.0 - min(change, 1.0), 1.0, f));

        float bass = jbLoud(0.1);
        float lit = 0.3 + 0.7 * saturate(dot(facing, sun)) / 0.75;
        float shine = pow(saturate(dot(facing, halfway)), 90.0);
        float3 sweet = stripe * lit * (0.7 + 0.5 * bass + 0.45 * BeatSwell) + shine * 0.9;
        sweet += jbTint(2.0, 0.0) * pow(1.0 - facing.z, 3.0) * 0.4;
        colour = lerp(sweet, colour, smoothstep(-0.5, 0.5, rim));
    }

    return colour;
}
