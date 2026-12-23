// Name: Cold Front
// Gold crescents glide through deep blue, each heaping up a bank of glowing cold ahead of it and leaving a dark wake behind. They keep meeting in pairs, press the cold between them until it glows like ice, and peel away to meet the next one, two beats at a time. Each crescent runs from dull copper to bright gold with its own part of the music, the bass in the middle and the treble at the edges. A build-up draws them all in and dims the cold, and the drop throws them outward. Every couple of minutes the blue and gold turn to violet and amber, then sea green and coral, and back.
// Family: Organic
// Tags: Colourful, 2D
// Added: 2026-12-23 18:40
// Particles: 28160

// Every crescent lives in its own cell of a grid and never leaves it, so no two ever collide. At each step the
// cells pair up, by turns across their side walls and across their top and bottom ones. A crescent's path runs from
// the wall where it last met someone to the next, brushing along each wall as it gets there, while its partner does
// the same on the other side. So each goes round its cell, and every so often a row or a column is dealt the other
// way round, which changes who meets whom. The picture stays the same in a mirror, left to right and top to bottom.
//
// The crescents are made of particles: each particle belongs to one crescent and keeps the same clock as all the
// others, so they all agree where everyone is. What they draw isn't colour but three layers (red: gold,
// green: cold, blue: shade), which Render turns into the picture. A crescent is the same few dots at every Detail
// setting (the cold and the shade are big soft ones, and more of them would only cost more); the rest stay hidden.
static const uint CfColumns = 22;        // even, so the middle of the picture is a wall and the halves mirror
static const uint CfRows = 10;
static const float CfCell = 0.29;        // a cell's width, in p units
static const float CfGap = 0.25;         // how far from the wall two partners pass, in cells
static const float CfBeats = 2.0;        // beats from one meeting to the next
static const float CfGather = 0.13;      // how much a build-up draws them in
static const float CfArcDots = 28.0;     // the dots in one crescent, its bank of cold, its wake, and its splinters
static const float CfBankDots = 14.0;
static const float CfWakeDots = 8.0;
static const float CfSplinters = 14.0;

// Where in its cell a crescent meets its partner on a turn. It takes the two sides (or the top and the bottom) by
// turns, so it keeps going round, except when its row or column is dealt afresh.
float2 cfSpot(float2 cell, float turn)
{
    turn = wrap(turn, 512.0);
    bool sideways = wrap(turn, 2.0) < 0.5;
    float2 c = sideways ? cell : cell.yx;
    float row = abs(c.y + 0.5);       // the same for a row (or column) and its mirror image
    float deal = floor(wrap(turn + 2.0 * row, 512.0) / 8.0);
    float coin = hash(float2(row * 3.7 + (sideways ? 1.0 : 9.0), deal * 1.31 + 2.7)) < 0.5 ? 0.0 : 1.0;
    float across = wrap(c.x + coin + floor(turn * 0.5), 2.0) < 0.5 ? 0.5 - CfGap : CfGap - 0.5;
    return sideways ? float2(across, 0.0) : float2(0.0, across);
}

// The way it's going there: from where it was to where it's off to next, along the wall. If it's off back where it
// came from, it goes on past first and curls round.
float2 cfWay(float2 before, float2 spot, float2 after)
{
    float2 way = after - before;
    return dot(way, way) > 0.01 ? normalize(way) : -normalize(before);
}

// The grid is drawn larger in the middle and finer towards the edges, and its rows and columns bow slowly in and
// out, the same on both sides of the mirror.
float2 cfLens(float2 q, float gather)
{
    float2 p = q * CfCell * (1.2 - 0.035 * length(q)) * (1.0 - CfGather * gather);
    p *= max(1.0, Aspect / 1.75);
    return p * (1.0 + 0.13 * float2(cos(2.7 * p.y) * cos(Time * 0.13), cos(2.3 * p.x) * sin(Time * 0.17 + 1.0)));
}

// The wave a drop sends out from the middle, pushing everything along as it passes.
float cfBlast(float r)
{
    if (DropPulse < 0.01)
    {
        return 0.0;
    }

    // A drop heard live arrives at half strength.
    float strength = SongMapped > 0.75 ? 1.0 : 0.5;
    float since = max(-log(DropPulse / strength) / 1.5, 0.0);
    float crest = r - since * 2.0;
    return strength * smoothstep(0.0, 0.2, since) * exp(-crest * crest * 9.0) * exp(-since * 0.8);
}

// Where a crescent is at a moment on its clock (counted in meetings).
float2 cfPath(float2 cell, float clock, float gather)
{
    float turn = floor(clock);
    float t = clock - turn;
    float2 a = cfSpot(cell, turn);
    float2 b = cfSpot(cell, turn + 1.0);
    float2 ta = cfWay(cfSpot(cell, turn - 1.0), a, b);
    float2 tb = cfWay(a, b, cfSpot(cell, turn + 2.0));
    float t2 = t * t;
    float t3 = t2 * t;
    float2 local = a * (2.0 * t3 - 3.0 * t2 + 1.0) + b * (3.0 * t2 - 2.0 * t3) + (ta * (t3 - 2.0 * t2 + t) + tb * (t3 - t2)) * 0.45;
    float2 p = cfLens(cell + 0.5 + local, gather);
    float r = length(p);
    return p + p / max(r, 0.05) * cfBlast(r) * 0.16;
}

// The way it's going, as an angle.
float cfHeading(float2 cell, float clock, float gather)
{
    float2 on = cfPath(cell, clock + 0.05, gather) - cfPath(cell, clock - 0.05, gather);
    return atan2(on.y, on.x + 1e-7);
}

float2 cfCellOf(uint id)
{
    uint who = id % (CfColumns * CfRows);
    return float2(who % CfColumns, who / CfColumns) - float2(CfColumns, CfRows) * 0.5;
}

// The meetings spread outward from the middle, a touch later the further out.
float cfClock(float2 cell, float beats)
{
    return beats / CfBeats - 0.05 * length(cell + 0.5);
}

float cfPart(float x)
{
    return (spectrum(x - 0.03) + spectrum(x) + spectrum(x + 0.03)) / 3.0 * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, so a quiet song shows as plainly as a loud one.
float cfLoud(float x)
{
    float sound = (cfPart(0.1) + cfPart(0.26) + cfPart(0.44) + cfPart(0.62)) * 0.25;
    return saturate((cfPart(x) - 0.62 * sound) / (0.6 * sound + 0.1));
}

// particle.data: x the clock in beats, y the bar's phase last frame, z how loud its part is (eased), w the build-up
// (eased). particle.velocity: x the tempo in beats a second, y the way it faces, turning smoothly after the way it goes.
void Spawn(inout Particle particle, uint id)
{
    particle.life = 1e9;
    particle.data = float4(0.0, BarPhase, 0.0, 0.0);
    float2 cell = cfCellOf(id);
    particle.velocity = float3(1.0, cfHeading(cell, cfClock(cell, 0.0), 0.0), 0.0);
}

void Simulate(inout Particle particle, uint id)
{
    float dt = min(DeltaTime, 0.05);
    float2 cell = cfCellOf(id);

    // The clock runs by itself, at the music's tempo when there's a beat to follow, and is only ever nudged into
    // step with the bar, so nothing jumps when a beat is found or lost.
    float tempo = particle.velocity.x;
    float moved = (BarPhase - particle.data.y) * 4.0;
    float nudge = 0.0;
    if (SongMapped > 0.25 && moved != 0.0)
    {
        if (moved > 0.0 && moved < 0.5)
        {
            tempo = lerp(tempo, clamp(moved / max(DeltaTime, 1e-4), 0.8, 3.0), 1.0 - exp(-dt * 1.5));
        }

        float behind = wrap(BarPhase * 4.0 - particle.data.x + CfBeats * 0.5, CfBeats) - CfBeats * 0.5;
        nudge = clamp(behind * 1.5, -0.25, 0.25) * tempo;
    }
    else if (SongMapped <= 0.25)
    {
        tempo = lerp(tempo, 1.0, 1.0 - exp(-dt * 0.7));
    }

    particle.velocity.x = tempo;
    particle.data.x = wrap(particle.data.x + (tempo + nudge) * dt, 512.0 * CfBeats);
    particle.data.y = BarPhase;

    float loud = cfLoud(0.1 + 0.6 * saturate(length((cell + 0.5) * float2(1.0, 1.2)) / 6.0));
    particle.data.z = lerp(particle.data.z, loud, 1.0 - exp(-dt * (loud > particle.data.z ? 14.0 : 4.0)));
    particle.data.w = lerp(particle.data.w, BuildUp, 1.0 - exp(-dt * 3.5));

    float turn = cfHeading(cell, cfClock(cell, particle.data.x), particle.data.w) - particle.velocity.y;
    turn = wrap(turn + PI, 2.0 * PI) - PI;
    particle.velocity.y = wrap(particle.velocity.y + turn * (1.0 - exp(-dt * 11.0)), 2.0 * PI);
}

Sprite Show(Particle particle, uint id)
{
    Sprite sprite = (Sprite)0;
    float2 cell = cfCellOf(id);
    float gather = particle.data.w;
    float loud = particle.data.z;
    float clock = cfClock(cell, particle.data.x);
    float2 at = cfPath(cell, clock, gather);
    float2 ahead;
    sincos(particle.velocity.y, ahead.y, ahead.x);
    if (abs(at.x) > Aspect + 0.3 || abs(at.y) > 1.3)
    {
        return sprite;
    }

    float part = floor(id / (CfColumns * CfRows));
    float scale = CfCell * (1.2 - 0.05 * length(cell + 0.5)) * (1.0 - CfGather * gather) * max(1.0, Aspect / 1.75);
    float2 side = float2(-ahead.y, ahead.x);

    if (part < CfArcDots)
    {
        // The crescent: an arc bowed the way it's going, thick in the middle and drawn out to points.
        float u = (part + 0.5) / CfArcDots * 2.0 - 1.0;
        float angle = u * 1.05;
        float2 arc = ahead * (cos(angle) - 0.62) + side * sin(angle);
        sprite.position = at + arc * 0.21 * scale;
        sprite.size = lerp(9.5, 3.0, u * u) * scale / 0.34;
        sprite.colour = float3(0.20 + 0.26 * loud, 0.0, 0.0) * (1.0 - 0.55 * u * u);
    }
    else if ((part -= CfArcDots) < CfBankDots)
    {
        // The bank of cold heaped up ahead: broad soft strokes laid across its way, fainter towards the edges.
        float u = (part + 0.5) / CfBankDots;
        float spread = frac(part * 0.6180340 + 0.3) * 2.0 - 1.0;
        sprite.position = at + (ahead * (0.08 + 0.80 * u) + side * spread * (0.18 + 0.36 * u)) * scale;
        sprite.streak = side * 0.34 * scale;
        sprite.size = 32.0;
        sprite.colour = float3(0.0, (0.22 + 0.38 * loud) * (1.0 - 0.35 * gather), 0.0) * (1.0 - u) * exp(-spread * spread * 1.6);
    }
    else if ((part -= CfBankDots) < CfWakeDots)
    {
        // The dark it leaves: a hollow right behind it, then a wake along the way it came.
        float u = (part + 0.5) / CfWakeDots;
        sprite.position = cfPath(cell, clock - 0.03 - 0.8 * u * u, gather) - ahead * 0.13 * scale * (1.0 - u);
        sprite.size = lerp(18.0, 28.0, u) * scale / 0.34;
        sprite.colour = float3(0.0, 0.0, 0.78) * (1.0 - u);
    }
    else if ((part -= CfWakeDots) < CfSplinters)
    {
        // Splinters struck off along the wall as two partners pass. They shrink away rather than fade.
        float turn = floor(clock);
        float t = clock - turn;
        float2 wall = cfSpot(cell, turn) / (0.5 - CfGap);
        float own = hash(float2(part * 2.13 + 7.0, 31.7 + 3.1 * abs(cell.x + 0.5) + 5.3 * abs(cell.y + 0.5)));
        float2 fling = wall.yx * (frac(part * 0.5) < 0.25 ? -1.0 : 1.0) * (0.15 + 0.55 * own) - wall * 0.3 * frac(own * 31.0);
        float gone = 1.0 - exp(-t * 3.5);
        float2 q = cell + 0.5 + wall * 0.5;
        sprite.position = cfLens(q + fling * gone, gather);
        sprite.streak = (cfLens(q + fling * (gone + 0.12), gather) - sprite.position) * exp(-t * 2.0);
        sprite.size = 2.6 * saturate(1.0 - t / (0.25 + 0.2 * own)) * smoothstep(0.0, 0.04, t);
        sprite.colour = float3(1.2 + 1.2 * loud, 0.0, 0.0);
    }

    // The engine dims each dot at the higher Detail settings, where most visuals draw more; these draw the same.
    sprite.colour /= max(ParticleWeight, 0.05);
    return sprite;
}

// The surface at a place: x the height of the cold (heaps up, hollows down), y the gold.
float2 cfSurface(float2 uv)
{
    float3 layer = particles(uv);
    return float2(layer.g * exp(-layer.b * 0.9), layer.r);
}

float3 Render(float2 uv, float2 p)
{
    float3 layer = particles(uv);
    float cold = layer.g * exp(-layer.b * 0.9);

    // Light from the upper left slides over the heaps and the gold.
    float2 e = float2(0.003 / Aspect, 0.003);
    float2 across = cfSurface(uv + float2(e.x, 0.0)) - cfSurface(uv - float2(e.x, 0.0));
    float2 down = cfSurface(uv + float2(0.0, e.y)) - cfSurface(uv - float2(0.0, e.y));
    float2 facing = across * 0.6 + down * 0.8;
    float light = clamp(facing.x * 6.0, -0.6, 1.0);
    float gleam = clamp(facing.y * 0.9, -0.55, 0.8);

    // Each beat sends a ring of brighter cold out from the middle.
    float since = saturate(-log(max(Beat, 0.004)) / 2.75);
    float crest = length(p) - since * 1.9;
    float ring = smoothstep(0.0, 0.12, since) * (1.0 - since) * exp(-crest * crest * 10.0);
    float blast = cfBlast(length(p));
    float2 m = abs(p) * 1.5;
    cold += 0.62 + 0.4 * (noise(m + float2(Time * 0.11, 3.0)) + noise(m * 1.9 - float2(5.0, Time * 0.14)) - 1.0);
    cold *= 1.0 + 0.5 * ring + 1.2 * blast;

    float shade = exp(-layer.b * 1.6);
    // Three pairs of colours, each held a while (the blue and gold longest) and then melting into the next.
    float hour = frac(Time / 150.0) * 5.0;
    float3 turns = saturate(float3(smoothstep(2.7, 3.0, hour), smoothstep(3.7, 4.0, hour), smoothstep(4.7, 5.0, hour)));
    float3 share = float3(1.0 - turns.x + turns.z, turns.x - turns.y, turns.y - turns.z);
    float3 deep = mul(share, float3x3(0.010, 0.055, 0.105,  0.035, 0.020, 0.115,  0.004, 0.060, 0.070));
    float3 blue = mul(share, float3x3(0.05, 0.46, 0.92,  0.36, 0.20, 0.98,  0.02, 0.58, 0.50));
    float3 ice = mul(share, float3x3(0.95, 1.35, 1.5,  1.30, 1.10, 1.6,  1.00, 1.5, 1.25));
    float3 dull = mul(share, float3x3(0.85, 0.30, 0.05,  0.90, 0.25, 0.06,  0.80, 0.16, 0.10));
    float3 hot = mul(share, float3x3(1.75, 1.3, 0.5,  1.80, 1.05, 0.35,  1.85, 0.85, 0.55));
    float3 colour = lerp(deep, blue, smoothstep(0.25, 1.1, cold)) * (0.5 + 0.6 * cold);
    colour = lerp(colour, ice, smoothstep(1.05, 2.1, cold));
    colour *= (1.0 + light) * (0.12 + 0.88 * shade);

    float gold = layer.r;
    float3 metal = lerp(dull, hot, smoothstep(0.2, 1.2, gold));
    return lerp(colour, metal * (0.75 + 0.25 * min(gold, 2.0)) * (1.0 + gleam), saturate(gold * 1.4));
}
