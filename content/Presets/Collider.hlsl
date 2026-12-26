// Name: Collider
// Two smoke rings, one amber and one mint, are fired at each other on every second beat. When they meet head-on they flatten together, race outwards, and open into a great scalloped flower of light, one flower inside the next. Each part of a flower glows with its own part of the music. A build-up fires the rings small and tight, and the drop sets off three collisions in a quick burst.
// Family: Particles
// Tags: Colourful, 3D
// Added: 2026-12-26 17:30
// Particles: 409600

// The air is a real three-dimensional simulation of vortex rings that share one axis: each ring is carried along, widened
// and narrowed by the air that all of them, itself included, set moving. That is why a ring flies at all, why the
// one behind shrinks and shoots through the one in front, and why two that meet head-on spread out for ever. Because
// the rings share an axis, the air at a place depends only on how far along the axis and how far from it that place
// is, so a ring is remembered as just that: along and away.
//
// The rings have to be remembered from one frame to the next where every speck of smoke can read them, and the only
// thing a visual can read back is its own last picture. So they are written into it: a line of dots along the bottom left
// edge, one pixel high and about a thousandth as bright as white. If the line can't be read (the first frame, a
// change of size, or while one visual blends into another) the smoke drifts on by itself and a fresh pair is fired.
static const int PairsKept = 10;          // every second beat fires a pair of rings, kept until ten pairs later
static const int Rings = 20;
static const int Dots = 42;               // two for each ring and a marked one at each end
static const float Reach = 4.0;
static const float MostSpin = 4.0;
static const float Clock = 32.0;          // rings are timed on a clock that wraps round after this many seconds
static const float RingLife = 4.8;
static const float Dim = 1.0 / 1024.0;    // how bright the dots are
static const float StartsAt = 0.5;        // how far apart from the middle, along the axis, they're fired
static const float Zoom = 2.3;

struct Ring
{
    float2 at;       // how far along the axis, and how wide
    float spin;      // how hard it rolls; positive flies to the right, 0 for none
    float birth;     // on the wrapping clock
};

// ---- Remembering the rings in the picture ----

// A number from 0 to 1 as a very dim shade. The picture keeps 1024 shades between Dim / 2 and Dim.
float3 toShade(float3 v)
{
    return (0.5 + 0.5 * saturate(v)) * Dim;
}

float3 readDot(int i)
{
    return PreviousFrame.Load(int3(i, (int)Resolution.y - 1, 0)).rgb / Dim * 2.0 - 1.0;
}

bool isShade(float3 v)
{
    return min(v.x, min(v.y, v.z)) > -0.01 && max(v.x, max(v.y, v.z)) < 1.01;
}

// The dots at both ends mark the line as this visual's own, drawn at this size.
float signature()
{
    return 0.1 + 0.8 * frac(Resolution.x * 0.6180340 + Resolution.y * 0.7548777 + 0.57);
}

bool remembered()
{
    return abs(readDot(0).x - signature()) < 0.002 && abs(readDot(Dots - 1).z - (1.0 - signature())) < 0.002;
}

Ring readRing(int i, bool known)
{
    Ring ring;
    ring.at = 0.0;
    ring.spin = 0.0;
    ring.birth = 0.0;
    if (known)
    {
        float3 coarse = readDot(1 + i * 2);
        if (isShade(coarse) && abs(coarse.z - 0.5) > 0.05)
        {
            float3 fine = readDot(2 + i * 2);
            ring.at = (saturate(coarse.xy) + saturate(fine.xy) / 1024.0) * 2.0 * Reach - Reach;
            ring.spin = (coarse.z * 2.0 - 1.0) * MostSpin;
            ring.birth = saturate(fine.z) * Clock;
        }
    }

    return ring;
}

// Now, on the wrapping clock, rounded down to the steps it's kept in, so that nothing begins a moment in the future.
float clockNow()
{
    return floor(wrap(Time, Clock) * 1024.0 / Clock) * Clock / 1024.0;
}

float ageOf(Ring ring)
{
    return wrap(Time - ring.birth, Clock);
}

float strengthNow(float age)
{
    // Hard at first, for the crash, then easing off, so the flower goes on opening until the next one.
    float easing = 0.16 + 0.84 * exp(-max(age - 0.15, 0.0) * 3.2);
    return easing * smoothstep(0.0, 0.12, age) * (1.0 - smoothstep(RingLife * 0.6, RingLife, age));
}

// ---- The air ----

// The roll is drawn thinner as the ring is stretched wider, and slowly spreads.
float softness(Ring ring)
{
    return (0.0035 + 0.0035 * ageOf(ring)) * min(0.4 / max(ring.at.y, 0.02), 1.5);
}

// How the air moves at a place (along the axis, away from it) because of one ring: the flow round a thin ring, with
// its two elliptic integrals worked out by short series, and the middle of the roll softened.
float2 ringFlow(Ring ring, float2 at)
{
    float age = ageOf(ring);
    float wide = max(ring.at.y, 0.02);
    float soft = softness(ring);
    float away = max(at.y, 1e-3);
    float along = at.x - ring.at.x;
    float far = along * along + (away + wide) * (away + wide) + soft;
    float near = along * along + (away - wide) * (away - wide) + soft;
    float m = near / far;
    float l = log(m);
    float first = 1.3862944 + m * (0.1119723 + m * 0.0725296) - l * (0.5 + m * (0.1213478 + m * 0.0288729));
    float second = 1.0 + m * (0.4630151 + m * 0.1077812) - l * m * (0.2452727 + m * 0.0412496);
    float k = ring.spin * strengthNow(age) / (2.0 * PI * sqrt(far));
    return k * float2(first + (wide * wide - away * away - along * along) / near * second,
                      along / away * ((wide * wide + away * away + along * along + soft) / near * second - first));
}

// ---- Firing rings, and carrying them along ----

// With no beat to follow, rings still come, this many seconds apart. A slow song's own beats must not be overtaken.
float unprompted()
{
    return SongMapped > 0.25 ? 3.0 : 1.7;
}

// How many pairs have been fired without a beat to call for them (counted round to 240), and when the last one was.
float2 firedAlone(bool known)
{
    float3 kept = known ? readDot(Dots - 1) : 0.0;
    return float2(floor(saturate(kept.x) * 240.0 + 0.5), saturate(kept.y) * Clock);
}

bool dueAlone(bool known)
{
    return known && Beat < 0.02 && wrap(Time - firedAlone(known).y, Clock) > unprompted();
}

// How many pairs there have been, for beats and without.
float firedCount(bool known)
{
    return wrap(floor(wrap(BeatCount, 240.0) * 0.5) + firedAlone(known).x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
}

bool newPair(bool known)
{
    return known && (dueAlone(known) || abs(readDot(0).y * 240.0 - floor(wrap(BeatCount, 240.0) * 0.5)) > 0.5);
}

Ring nextRing(int i)
{
    bool known = remembered();
    Ring me = readRing(i, known);
    float count = firedCount(known);
    // Until the line can be read, a pair (or the drop's three) is fired afresh every frame, ready for when it can.
    bool newDrop = DropPulse > (known ? readDot(0).z : 0.0) + 0.3;
    // How many pairs until this ring's place is used again.
    int turns = (int)((uint)((i >> 1) - (int)wrap(count, (float)PairsKept) + PairsKept) % (uint)PairsKept);
    float side = (i & 1) == 0 ? 1.0 : -1.0;

    if (newDrop && turns >= 4 && turns < 7)
    {
        // The drop: three pairs, one behind the other, the first about to meet. They take the places of rings old enough
        // to have nearly faded.
        float k = 6 - turns;
        me.at = float2(-side * (0.28 + 0.3 * k), 0.5 - 0.08 * k);
        me.spin = side * 2.9;
        me.birth = clockNow();
    }
    else if ((!known || newPair(known)) && turns == 0)
    {
        // The two sides take turns to be amber and mint.
        side *= wrap(count, 2.0) < 0.5 ? 1.0 : -1.0;
        me.at = float2(-side * StartsAt, 0.4 * (1.0 - 0.35 * BuildUp));
        me.spin = side * (1.75 + 0.5 * Intensity + 0.25 * Bass) * (1.0 - 0.4 * BuildUp);
        me.birth = clockNow();
    }
    else if (me.spin != 0.0)
    {
        float2 flow = 0.0;
        [loop]
        for (int j = 0; j < Rings; j++)
        {
            Ring other = readRing(j, known);
            if (other.spin != 0.0)
            {
                flow += ringFlow(other, me.at);
            }
        }

        float speed = length(flow);
        flow *= min(1.0, 3.0 / max(speed, 1e-4));
        me.at += flow * min(DeltaTime, 0.05);
        if (ageOf(me) > RingLife)
        {
            me.spin = 0.0;
        }
    }

    me.at = clamp(me.at, float2(-Reach, 0.03), Reach * 0.98);
    return me;
}

float3 rememberDot(int i)
{
    float3 value;
    if (i == 0)
    {
        value = float3(signature(), floor(wrap(BeatCount, 240.0) * 0.5) / 240.0, DropPulse * 0.99);
    }
    else if (i == Dots - 1)
    {
        bool known = remembered();
        float2 alone = firedAlone(known);
        alone.x = wrap(alone.x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
        alone.y = newPair(known) || !known ? clockNow() : alone.y;
        value = float3(alone.x / 240.0, alone.y / Clock, 1.0 - signature());
    }
    else
    {
        Ring ring = nextRing((i - 1) >> 1);
        float2 place = saturate((ring.at + Reach) / (2.0 * Reach)) * 1024.0;
        float2 coarse = min(floor(place), 1023.0);
        value = (i & 1) == 1
            ? float3(coarse / 1024.0, ring.spin / MostSpin * 0.5 + 0.5)
            : float3(place - coarse, ring.birth / Clock);
    }

    return toShade(value);
}

// ---- The smoke ----

float3 cameraEye()
{
    float angle = 1.08 + 0.3 * sin(Time * 0.083);
    float lift = 0.3 + 0.16 * sin(Time * 0.061 + 1.0);
    return 2.9 * float3(sin(angle) * cos(lift), sin(lift), cos(angle) * cos(lift));
}

// Every speck belongs to one ring's place, and is fired again with each new ring there.
int ringOf(uint id)
{
    return (int)(id % (uint)Rings);
}

float roundOf(uint id)
{
    return fixedRandom(id, 2.0) * 2.0 * PI;
}

// position.xy: along the axis and away from it; position.z how wide its ring is. velocity.xy the same way,
// velocity.z how far it is from the middle of its ring's roll.
// data: x the birth of the ring it was fired with, y the time since, zw which way it lies from the ring's middle.
void Spawn(inout Particle particle, uint id)
{
    particle.position = float3(0.0, 0.4, 0.4);
    particle.velocity = 0.0;
    particle.life = 1e6;
    particle.data = float4(-1.0, 100.0, 0.0, 0.0);
}

void Simulate(inout Particle particle, uint id)
{
    float dt = clamp(DeltaTime, 1e-4, 0.05);
    bool known = remembered();
    Ring mine = readRing(ringOf(id), known);

    if (mine.spin != 0.0 && abs(mine.birth - particle.data.x) > 0.001)
    {
        // Much of the smoke leaves as a sheet, a short pipe of it just behind the ring, which the ring then rolls up.
        float way = mine.spin > 0.0 ? 1.0 : -1.0;
        float back = fixedRandom(id, 3.0);
        bool sheet = fixedRandom(id, 4.0) < 0.5;
        float2 loose = (float2(random(id, 5.0) + random(id, 6.0), random(id, 7.0) + random(id, 8.0)) - 1.0) * 0.045;
        particle.position.xy = mine.at + (sheet ? float2(-way * back * 0.14, 0.004 * (random(id, 9.0) - 0.5) + 0.03 * back) : loose);
        particle.velocity = 0.0;
        particle.data = float4(mine.birth, 0.0, 0.0, 0.0);
    }
    else
    {
        particle.data.y += DeltaTime;
    }

    if (particle.data.y < RingLife)
    {
        float2 at = particle.position.xy;
        float2 flow = 0.0;
        [loop]
        for (int i = 0; i < Rings; i++)
        {
            Ring ring = readRing(i, known);
            if (ring.spin != 0.0)
            {
                flow += ringFlow(ring, at);
            }
        }

        // Smoke that has lost its ring drifts on, easing off.
        bool carried = mine.spin != 0.0 && abs(mine.birth - particle.data.x) <= 0.001;
        if (!carried)
        {
            flow = lerp(flow, particle.velocity.xy, exp(-3.0 * dt));
        }

        flow *= min(1.0, 4.0 / max(length(flow), 1e-4));
        at += flow * dt;
        at.y = max(at.y, 0.004);
        particle.position.xy = at;
        particle.velocity.xy = flow;
        if (carried)
        {
            float2 lies = at - mine.at;
            particle.position.z = mine.at.y;
            particle.velocity.z = length(lies);
            particle.data.zw = lies / max(length(lies), 0.02);
        }
    }
}

float coPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, so a quiet song shows as plainly as a loud one.
float coLoud(float x)
{
    float sound = (coPart(0.08) + coPart(0.26) + coPart(0.44) + coPart(0.62)) * 0.25;
    return saturate((coPart(x) - 0.62 * sound) / (0.6 * sound + 0.1));
}

// Where a speck is in the room. A ring that has been stretched wide goes wavy, as real ones do before they break up.
float3 inRoom(float2 at, float wide, float turn)
{
    float wavy = 0.085 * smoothstep(0.45, 1.5, wide);
    float away = at.y * (1.0 + wavy * cos(turn * 10.0));
    return float3(at.x + wavy * 0.9 * sin(turn * 10.0) * at.y, away * sin(turn), away * cos(turn));
}

Sprite Show(Particle particle, uint id)
{
    Sprite sprite = (Sprite)0;
    float age = particle.data.y;
    if (age < RingLife)
    {
        float turn = roundOf(id) + Time * 0.05;
        float3 eye = cameraEye();
        float3 place = inRoom(particle.position.xy, particle.position.z, turn);
        float3 seen = project(place, eye, 0.0, Zoom, 0.0);
        float3 before = project(inRoom(particle.position.xy - particle.velocity.xy * 0.016, particle.position.z, turn), eye, 0.0, Zoom, 0.0);

        // Lit from above and a little to one side, as a round roll of smoke would be.
        float3 facing = float3(particle.data.z, particle.data.w * sin(turn), particle.data.w * cos(turn));
        float lit = 0.5 + 0.5 * dot(facing, normalize(float3(0.25, 0.85, 0.45)));

        // The music runs round the ring, deep notes at the bottom and high ones at the top, the same on both sides.
        float loud = coLoud(0.08 + 0.56 * (0.5 + 0.5 * sin(turn)));
        bool amber = (ringOf(id) & 1) == 0;
        float shade = fixedRandom(id, 10.0);
        float3 deep = amber ? float3(0.85, 0.12, 0.03) : float3(0.02, 0.28, 0.34);
        float3 high = amber ? float3(1.3, 0.62, 0.16) : float3(0.45, 1.15, 0.85);
        float3 colour = lerp(deep, high, saturate(lit * 0.9 + shade * 0.25));

        float fade = smoothstep(0.0, 0.12, age) * (1.0 - smoothstep(RingLife * 0.5, RingLife, age));
        sprite.position = float2(seen.x, -seen.y);
        sprite.streak = float2(seen.x - before.x, before.y - seen.y);
        sprite.size = seen.z > 0.2 ? 3.1 / seen.z : 0.0;
        sprite.colour = colour * fade * 1.75 * (0.5 + 0.5 * lit) * (0.6 + 0.85 * loud + 0.4 * BeatSwell) * (0.4 + 0.75 * exp(-pow(particle.velocity.z / 0.34, 2.0))) * smoothstep(0.03, 0.3, particle.position.y) * exp(-(seen.z - 2.9) * 0.35);
    }

    return sprite;
}

float3 Render(float2 uv, float2 p)
{
    int2 pixel = (int2)(uv * Resolution);
    float3 colour;
    if (pixel.y == (int)Resolution.y - 1 && pixel.x < Dots)
    {
        colour = rememberDot(pixel.x);
    }
    else
    {
        // A dark room, faintly plum where the flowers open.
        float3 room = lerp(float3(0.012, 0.016, 0.04), float3(0.1, 0.03, 0.115), exp(-dot(p, p) * 0.7));
        colour = room + particles(uv);
    }

    return colour;
}
