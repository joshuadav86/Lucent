// Name: Undertow
// A quarter of a million flakes of metal leaf ride a pool of dark liquid, seen from just above, and the liquid is really simulated: every whirlpool in it pushes all the others around. Slow eddies turn underneath the whole time. Each beat fires two jets of coloured pigment, outwards from the middle on one beat and inwards from the edges on the next, which roll up into spinning pairs, race across, collide and tear into swirls. A build-up drags the whole pool down into one great whirlpool, and the drop throws it out again as a ring of jets.
// Family: Particles
// Tags: Colourful, 3D
// Added: 2026-12-26 16:30
// Particles: 262144

// The liquid is a vortex simulation: the flow is the sum of a few dozen whirls, and each whirl is carried
// along by all the others. That is how thin sheets of liquid really behave, so jets, collisions, orbiting pairs and
// long torn swirls all come about by themselves; nothing here draws them.
//
// The whirls have to be remembered from one frame to the next where every flake can read them, and the only
// thing a visual can read back is its own last picture. So they are written into it: a line of dots along the
// bottom left edge, one pixel high and about a thousandth as bright as white, holds where each whirl is, how hard
// it spins and when it began. If the line can't be read (the first frame, a change of size, or while one visual
// blends into another) the liquid starts again from its slow eddies.
static const int Eddies = 8;             // big slow whirls that never stop
static const int BeatsKept = 12;         // each beat fires four whirls (two jets), kept until twelve beats later
static const int Whirls = 56;            // Eddies + BeatsKept * 4
static const float Reach = 4.0;          // the liquid's whirls stay within this of the middle
static const float MostSpin = 4.0;
static const float Clock = 32.0;         // whirls are timed on a clock that wraps round after this many seconds
static const float JetLife = 4.0;
static const float Unprompted = 2.4;     // with no beat to follow, jets still come, this many seconds apart
static const float Dim = 1.0 / 1024.0;   // how bright the line of dots is

static const float Zoom = 2.55;

struct Whirl
{
    float2 at;
    float spin;      // how much liquid it carries round, anticlockwise positive; 0 for none
    float birth;     // on the wrapping clock
};

// ---- Remembering the whirls in the picture ----

// A number from 0 to 1 as a very dim shade. The picture keeps 1024 shades between Dim / 2 and Dim.
float3 toShade(float3 v)
{
    return (0.5 + 0.5 * saturate(v)) * Dim;
}

float3 fromShade(float3 shade)
{
    return shade / Dim * 2.0 - 1.0;
}

float3 readDot(int i)
{
    return fromShade(PreviousFrame.Load(int3(i, (int)Resolution.y - 1, 0)).rgb);
}

bool isShade(float3 v)
{
    return min(v.x, min(v.y, v.z)) > -0.01 && max(v.x, max(v.y, v.z)) < 1.01;
}

// The dots at both ends mark the line as this visual's own, drawn at this size. After a change of size the old picture
// is stretched to fit, and while one visual melts into another it's shifted, and then the dots no longer mean anything:
// one mark could still land in its place by chance, but not both.
float signature()
{
    return 0.1 + 0.8 * frac(Resolution.x * 0.6180340 + Resolution.y * 0.7548777);
}

bool remembered()
{
    return abs(readDot(0).x - signature()) < 0.002 && abs(readDot(1 + Whirls * 2).z - (1.0 - signature())) < 0.002;
}

// Where a slow eddy would like to be. They wander, so the pool never settles into a pattern.
float2 eddyHome(int i)
{
    float k = i;
    float angle = k * 2.39996 + Time * 0.017;
    float away = 0.75 + 1.35 * frac(k * 0.618 + 0.2);
    return float2(cos(angle) * 1.35, sin(angle)) * away
         + 0.22 * float2(sin(Time * 0.13 + k * 1.7), cos(Time * 0.11 + k * 2.3));
}

float eddySpin(int i)
{
    float way = (i & 1) == 0 ? 1.0 : -1.0;
    return way * (1.7 + 0.8 * frac(i * 0.37));
}

Whirl freshEddy(int i)
{
    Whirl whirl;
    whirl.at = eddyHome(i);
    whirl.spin = eddySpin(i);
    whirl.birth = 0.0;
    return whirl;
}

Whirl readWhirl(int i, bool known)
{
    Whirl whirl;
    whirl.at = 0.0;
    whirl.spin = 0.0;
    whirl.birth = 0.0;
    if (known)
    {
        float3 coarse = readDot(1 + i * 2);
        if (isShade(coarse) && abs(coarse.z - 0.5) > 0.002)
        {
            float3 fine = readDot(2 + i * 2);
            whirl.at = (saturate(coarse.xy) + saturate(fine.xy) / 1024.0) * 2.0 * Reach - Reach;
            whirl.spin = (coarse.z * 2.0 - 1.0) * MostSpin;
            whirl.birth = saturate(fine.z) * Clock;
        }
    }
    else if (i < Eddies)
    {
        whirl = freshEddy(i);
    }

    return whirl;
}

// Now, on the wrapping clock, rounded down to the steps it's kept in, so that nothing begins a moment in the future.
float clockNow()
{
    return floor(wrap(Time, Clock) * 1024.0 / Clock) * Clock / 1024.0;
}

float ageOf(Whirl whirl)
{
    return wrap(Time - whirl.birth, Clock);
}

// How strongly a whirl turns now, and how wide its eye is (squared). A jet's whirls spin up over a moment,
// spread as the liquid's thickness wears them out, and are gone after a few seconds.
float strengthNow(int i, float age)
{
    return i < Eddies ? 1.0 : smoothstep(0.0, 0.22, age) * (1.0 - smoothstep(JetLife * 0.45, JetLife, age));
}

float eyeSquared(int i, float age)
{
    return i < Eddies ? 0.16 : 0.012 + 0.011 * min(age, JetLife);
}

// Where the jets and the great whirlpool start from.
float2 middle()
{
    return 0.28 * float2(sin(Time * 0.11), cos(Time * 0.083));
}

// The jets fired so far without a beat to call for them (counted round to 240), and when the last jets of any kind
// went. This is the last dot of the line.
float2 firedAlone(bool known)
{
    float3 kept = known ? readDot(1 + Whirls * 2) : 0.0;
    return float2(floor(saturate(kept.x) * 240.0 + 0.5), saturate(kept.y) * Clock);
}

// True when it's time for a jet that no beat has called for.
bool dueAlone(bool known)
{
    return known && Beat < 0.02 && BuildUp < 0.05 && wrap(Time - firedAlone(known).y, Clock) > Unprompted;
}

// How many jets there have been, beats and all: which place the next one takes, which way it points, its colour.
float jetCount(bool known)
{
    return wrap(wrap(BeatCount, 240.0) + firedAlone(known).x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
}

bool newJet(bool known)
{
    return known && (dueAlone(known) || abs(readDot(0).y * 240.0 - wrap(BeatCount, 240.0)) > 0.5);
}

// How far a build-up has drawn the pool into one whirlpool. The drop lets go of it.
float gathered()
{
    return max(BuildUp * BuildUp, pow(saturate(DropPulse), 5.0));
}

float2 greatPull(float2 at)
{
    float2 r = at - middle();
    float squared = dot(r, r);
    float pull = gathered();
    float2 flow = float2(-r.y, r.x) * (1.15 * pull / (squared + 0.16));
    flow -= r * (0.2 * pull * BuildUp / (squared + 0.16));
    float burst = DropPulse * DropPulse;
    return flow + r * (0.9 * burst * burst * exp(-squared * 0.7));
}

// ---- Moving the whirls (one pixel of the line each) ----

// The four whirls a beat fires: a pair turning opposite ways drives a jet between them and is carried along by it.
// One beat's two jets leave the middle back to back; the next beat's come in from either side and meet.
Whirl jetWhirl(float beat, int corner)
{
    float angle = beat * 0.7854 + floor(beat / 8.0) * 0.41 + (corner >= 2 ? PI : 0.0);
    float2 ahead = float2(cos(angle), sin(angle));
    float2 side = float2(-ahead.y, ahead.x);
    float way = (corner & 1) == 0 ? 1.0 : -1.0;
    float first = wrap(beat, 4.0) < 0.5 ? 1.3 : 1.0;

    Whirl whirl;
    float2 from = wrap(beat, 2.0) < 0.5 ? ahead * 0.24 : -ahead * float2(1.45, 0.85);
    whirl.at = middle() + from + side * way * 0.125 * first;
    whirl.spin = way * first * (0.85 + 0.5 * Intensity + 0.3 * Bass) * (1.0 - 0.75 * BuildUp);
    whirl.birth = clockNow();
    return whirl;
}

// The drop's ring: eight jets at once.
Whirl dropWhirl(int k)
{
    float angle = (k >> 1) * (PI / 4.0) + 0.2;
    float2 ahead = float2(cos(angle), sin(angle));
    float2 side = float2(-ahead.y, ahead.x);
    float way = (k & 1) == 0 ? 1.0 : -1.0;

    Whirl whirl;
    whirl.at = middle() + ahead * 0.6 + side * way * 0.1;
    whirl.spin = way * 1.35;
    whirl.birth = clockNow();
    return whirl;
}

Whirl nextWhirl(int i)
{
    bool known = remembered();
    Whirl me = readWhirl(i, known);
    if (i < Eddies)
    {
        // An eddy always turns the way it should, and one that couldn't be read starts again.
        if (me.spin == 0.0)
        {
            me = freshEddy(i);
        }
        me.spin = eddySpin(i);
    }

    float3 header = readDot(0);
    float beat = jetCount(known);
    bool newBeat = newJet(known);
    bool newDrop = known && DropPulse > header.z + 0.3;

    int jet = i - Eddies;
    int group = jet >> 2;
    int thisGroup = (int)wrap(beat, (float)BeatsKept);
    // How many beats until this whirl's place is used again; the drop's ring takes the four that have longest.
    int turns = (int)((uint)(group - thisGroup + BeatsKept) % (uint)BeatsKept);

    if (jet >= 0 && newDrop && turns >= BeatsKept - 4)
    {
        me = dropWhirl((BeatsKept - 1 - turns) * 4 + (jet & 3));
    }
    else if (jet >= 0 && newBeat && turns == 0)
    {
        me = jetWhirl(beat, jet & 3);
    }
    else if (me.spin != 0.0)
    {
        // Carried by every other whirl.
        float2 flow = greatPull(me.at);
        [loop]
        for (int j = 0; j < Whirls; j++)
        {
            Whirl other = readWhirl(j, known);
            if (j != i && other.spin != 0.0)
            {
                float age = ageOf(other);
                float2 r = me.at - other.at;
                flow += float2(-r.y, r.x) * (other.spin * strengthNow(j, age) / (2.0 * PI) / (dot(r, r) + eyeSquared(j, age)));
            }
        }

        if (jet < 0)
        {
            flow = flow * 0.55 + (eddyHome(i) - me.at) * 0.35;
        }

        float speed = length(flow);
        flow *= min(1.0, 2.0 / max(speed, 1e-4));
        me.at += flow * min(DeltaTime, 0.05);
        if (jet >= 0 && ageOf(me) > JetLife)
        {
            me.spin = 0.0;
        }
    }

    me.at = clamp(me.at, -Reach * 0.98, Reach * 0.98);
    return me;
}

float3 rememberDot(int i)
{
    float3 value;
    if (i == 0)
    {
        value = float3(signature(), wrap(BeatCount, 240.0) / 240.0, DropPulse * 0.99);
    }
    else if (i == 1 + Whirls * 2)
    {
        bool known = remembered();
        float2 alone = firedAlone(known);
        alone.x = wrap(alone.x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
        alone.y = newJet(known) || !known ? clockNow() : alone.y;
        value = float3(alone.x / 240.0, alone.y / Clock, 1.0 - signature());
    }
    else
    {
        Whirl whirl = nextWhirl((i - 1) >> 1);
        float2 place = saturate((whirl.at + Reach) / (2.0 * Reach)) * 1024.0;
        float2 coarse = min(floor(place), 1023.0);
        value = (i & 1) == 1
            ? float3(coarse / 1024.0, whirl.spin / MostSpin * 0.5 + 0.5)
            : float3(place - coarse, whirl.birth / Clock);
    }

    return toShade(value);
}

// ---- The flakes ----

// The camera looks down at the pool at a slant and drifts slowly round it.
float3 cameraEye()
{
    float angle = Time * 0.021;
    float lift = 0.9 + 0.1 * sin(Time * 0.037);
    return 3.1 * float3(sin(angle) * cos(lift), sin(lift), cos(angle) * cos(lift));
}

// position.xy is the place on the pool and position.z the height of the liquid there.
float3 inWorld(float3 place)
{
    return float3(place.x, place.z, place.y);
}

float3 seenAt(float3 place)
{
    float3 seen = project(inWorld(place), cameraEye(), 0.0, Zoom, 0.0);
    return float3(seen.x, -seen.y, seen.z);
}

void Spawn(inout Particle particle, uint id)
{
    // Scattered evenly over the picture, wherever that is on the pool, so none are wasted out of sight.
    float2 p = float2((random(id, 1.0) * 2.0 - 1.0) * Aspect, random(id, 2.0) * 2.0 - 1.0) * 1.12;
    float3 eye = cameraEye();
    float3 ray = cameraRay(eye, 0.0, float2(p.x, -p.y), Zoom, 0.0);
    float3 hit = eye + ray * (eye.y / max(-ray.y, 0.05));
    particle.position = float3(hit.x, hit.z, 0.0);
    particle.velocity = 0.0;
    particle.life = lerp(4.0, 9.0, random(id, 3.0)) * (ParticleReset > 0.5 ? random(id, 4.0) : 1.0);
    particle.data = 0.0;
}

// data: x how freshly dyed (0..1), y which dye, z how deep in a whirl, w unused
void Simulate(inout Particle particle, uint id)
{
    float dt = min(DeltaTime, 0.05);
    float2 at = particle.position.xy;
    bool known = remembered();

    float2 flow = greatPull(at);
    float2 r = at - middle();
    float well = 0.2 / (dot(r, r) + 0.2);
    float height = -1.15 * gathered() * well * well;
    float dyed = 0.0;

    [loop]
    for (int i = 0; i < Whirls; i++)
    {
        Whirl whirl = readWhirl(i, known);
        if (whirl.spin != 0.0)
        {
            float age = ageOf(whirl);
            float strength = strengthNow(i, age);
            float eye = eyeSquared(i, age);
            float2 away = at - whirl.at;
            float squared = dot(away, away);
            float near = eye / (squared + eye);
            flow += float2(-away.y, away.x) * (whirl.spin * strength / (2.0 * PI) / (squared + eye));
            if (i < Eddies)
            {
                flow -= away * near * 0.13;
                height -= 0.24 * near * near;
            }
            else
            {
                flow -= away * (near * strength * 0.4);
                height -= 0.2 * strength * near * near;
                // Pigment pours in where a jet starts.
                dyed = max(dyed, (1.0 - smoothstep(0.1, 0.24, age)) * exp(-squared * 26.0));
            }
        }
    }

    float speed = length(flow);
    flow *= min(1.0, 2.5 / max(speed, 1e-4));
    at += flow * dt;

    float ease = 1.0 - exp(-dt * 14.0);
    float before = particle.position.z;
    height = particle.age < 0.05 ? height : lerp(before, height, ease);
    float climb = particle.age < 0.05 ? 0.0 : (height - before) / max(dt, 1e-3);
    particle.position = float3(at, height);
    particle.velocity = lerp(particle.velocity, float3(flow, clamp(climb, -2.0, 2.0)), ease);

    if (dyed > particle.data.x && dyed > fixedRandom(id, 9.0) * 0.8 + 0.1)
    {
        particle.data.x = 1.0;
        particle.data.y = wrap(BeatCount + firedAlone(known).x, 240.0);
        particle.life = max(particle.life, 6.0);
    }
    particle.data.x *= exp(-dt * 0.22);

    float3 seen = seenAt(particle.position);
    if (abs(seen.x) > Aspect * 1.25 || abs(seen.y) > 1.3)
    {
        particle.life = min(particle.life, 0.0);
    }
}

float udPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, so a quiet song shows as plainly as a loud one.
float udLoud(float x)
{
    float sound = (udPart(0.08) + udPart(0.26) + udPart(0.44) + udPart(0.62)) * 0.25;
    return saturate((udPart(x) - 0.62 * sound) / (0.6 * sound + 0.1));
}

// The pigments, a set of four for each eight beats.
float3 pigment(float beat)
{
    float which = wrap(beat, 4.0);
    float set = wrap(floor(beat / 8.0), 2.0);
    float3 a = which < 0.5 ? float3(1.5, 0.22, 0.1) : which < 1.5 ? float3(1.45, 0.75, 0.08) : which < 2.5 ? float3(1.4, 0.12, 0.38) : float3(1.5, 0.5, 0.2);
    float3 b = which < 0.5 ? float3(0.75, 0.16, 1.6) : which < 1.5 ? float3(1.45, 0.8, 0.1) : which < 2.5 ? float3(1.5, 0.2, 0.6) : float3(1.3, 0.75, 0.95);
    return set < 0.5 ? a : b;
}

Sprite Show(Particle particle, uint id)
{
    float3 eye = cameraEye();
    float3 seen = seenAt(particle.position);
    float3 seenBefore = seenAt(particle.position - particle.velocity * 0.04);
    float3 place = inWorld(particle.position);
    float speed = length(particle.velocity.xy);

    // A flake lies along the flow, with a tilt of its own, and shines like brushed metal: where the flow runs
    // square to the light. Round every whirl that makes a bright bow that shows which way the liquid turns.
    float3 own = float3(fixedRandom(id, 5.0), fixedRandom(id, 6.0), fixedRandom(id, 7.0)) - 0.5;
    float3 along = normalize(inWorld(particle.velocity) + own * (0.05 + speed * 0.5) + 1e-5);
    float turn = Time * 0.021 + 0.9;
    float3 light = normalize(float3(sin(turn), 0.42, cos(turn)));
    float3 between = normalize(light + normalize(eye - place));
    float across = dot(along, between);
    float shine = pow(saturate(1.0 - across * across), 7.0);

    // Two-tone leaf: ink blue where it's turned away, turquoise where it catches the light, with a gold flake here
    // and there. Each flake answers to its own part of the music.
    float kind = fixedRandom(id, 8.0);
    float loud = udLoud(0.08 + kind * 0.56);
    float3 dark = lerp(float3(0.015, 0.2, 0.42), float3(0.07, 0.1, 0.5), kind);
    float3 bright = kind > 0.86 ? float3(2.6, 1.25, 0.3) : lerp(float3(0.04, 0.95, 0.85), float3(0.1, 0.5, 1.25), kind);
    float3 colour = dark * (1.1 + 1.3 * loud) + bright * shine * (0.6 + 1.6 * loud);
    colour *= 0.6 + 1.3 * smoothstep(0.05, 0.75, speed);

    float dye = particle.data.x;
    float3 ink = pigment(particle.data.y);
    colour = lerp(colour, ink * (0.5 + 1.2 * shine + 0.7 * BeatSwell + 0.5 * loud), saturate(dye * 1.8));

    // Down in a whirl the light doesn't reach, and the far side of the pool falls into shadow.
    colour *= exp(particle.position.z * 0.9);
    colour *= exp(-max(seen.z - 2.8, 0.0) * 0.2);
    colour *= saturate(particle.age * 1.5) * saturate(particle.life * 1.2);

    Sprite sprite = (Sprite)0;
    sprite.position = seen.xy;
    sprite.streak = seen.xy - seenBefore.xy;
    sprite.size = seen.z > 0.2 ? 2.8 / max(seen.z, 0.5) : 0.0;
    sprite.colour = colour * (0.6 + 0.8 * fixedRandom(id, 10.0));
    return sprite;
}

float3 Render(float2 uv, float2 p)
{
    int2 pixel = (int2)(uv * Resolution);
    float3 colour;
    if (pixel.y == (int)Resolution.y - 1 && pixel.x <= Whirls * 2 + 1)
    {
        colour = rememberDot(pixel.x);
    }
    else
    {
        float3 pool = lerp(float3(0.004, 0.016, 0.032), float3(0.002, 0.005, 0.014), saturate(length(p) * 0.6));
        // A short trail. What's added each frame is matched to how much of it fades, so the picture is as bright at
        // every frame rate.
        float fade = pow(0.45, DeltaTime * 60.0);
        colour = (pool + particles(uv)) * (3.2 * (1.0 - fade)) + previous(uv) * fade;
    }

    return colour;
}
