// Name: Vortex Street
// Coloured ink runs across a sheet of paper in dozens of fine parallel lines, blue above and red below, until it meets a black disc. Behind the disc the liquid can't close up smoothly, so on every beat it sheds a whirl, first from one side and then from the other, and the lines wind up into a street of blue and red spirals. Each line listens to its own part of the music and is printed thicker where it's loud, so the last few seconds of the song stream across the page. A build-up calms the ink into smooth, even lines, and the drop breaks it into a rush of whirls.
// Family: Particles
// Tags: Colourful, Geometric
// Added: 2026-12-26 17:00
// Particles: 311296

// The flow is a real one, worked out with vortices: a steady stream bending round a disc, plus a couple of dozen
// whirls that are carried along by the stream and by each other. Each whirl has a mirror image inside the disc, which
// is what keeps the ink from ever flowing through it. The spirals aren't drawn anywhere: the ink is only carried.
//
// The whirls have to be remembered from one frame to the next where every speck of ink can read them, and the only
// thing a visual can read back is its own last picture. So they are written into it, in a patch of dots in the
// middle of the disc, too dark to tell from black. If the patch can't be read (the first frame, a change of size, or
// while one visual blends into another) the stream starts again without whirls.
static const int Whirls = 24;
static const int Dots = 50;               // two for each whirl and a marked one at each end
static const int DotsAcross = 10;
static const float Reach = 4.0;           // whirls are kept within this of the middle of the page
static const float MostSpin = 2.0;
static const float Clock = 32.0;          // whirls are timed on a clock that wraps round after this many seconds
static const float WhirlLife = 9.0;
static const float Dim = 1.0 / 1024.0;    // how bright the dots are

static const float Disc = 0.25;          // its radius, in p units
static const float Lines = 72.0;

struct Whirl
{
    float2 at;
    float spin;      // 0 for none
    float birth;     // on the wrapping clock
};

float2 discAt()
{
    return float2(-0.5 * Aspect, 0.0);
}

float stream()
{
    return 0.72 + 0.25 * max(BuildUp, DropPulse);
}

// Seconds from one time a speck sets off to the next: long enough to cross the page, however wide it is.
float passage()
{
    return max(6.8, (2.0 * Aspect + 0.4) / 0.72 + 1.2);
}

// ---- Remembering the whirls in the picture ----

// A number from 0 to 1 as a very dim shade. The picture keeps 1024 shades between Dim / 2 and Dim.
float3 toShade(float3 v)
{
    return (0.5 + 0.5 * saturate(v)) * Dim;
}

int2 firstDot()
{
    // The middle of the disc, worked out in whole numbers so that every shader finds the same dot.
    return int2((int)((uint)Resolution.x / 4u) - DotsAcross / 2, (int)((uint)Resolution.y / 2u) - 3);
}

float3 readDot(int i)
{
    int2 place = firstDot() + int2((uint)i % (uint)DotsAcross, (uint)i / (uint)DotsAcross);
    return PreviousFrame.Load(int3(place, 0)).rgb / Dim * 2.0 - 1.0;
}

bool isShade(float3 v)
{
    return min(v.x, min(v.y, v.z)) > -0.01 && max(v.x, max(v.y, v.z)) < 1.01;
}

// The dots at both ends mark the patch as this visual's own, drawn at this size.
float signature()
{
    return 0.1 + 0.8 * frac(Resolution.x * 0.6180340 + Resolution.y * 0.7548777 + 0.31);
}

bool remembered()
{
    return abs(readDot(0).x - signature()) < 0.002 && abs(readDot(Dots - 1).z - (1.0 - signature())) < 0.002;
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
        if (isShade(coarse) && abs(coarse.z - 0.5) > 0.03)
        {
            float3 fine = readDot(2 + i * 2);
            whirl.at = (saturate(coarse.xy) + saturate(fine.xy) / 1024.0) * 2.0 * Reach - Reach;
            whirl.spin = (coarse.z * 2.0 - 1.0) * MostSpin;
            whirl.birth = saturate(fine.z) * Clock;
        }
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

// A whirl winds up as it comes away from the disc, and wears out at the end. A build-up calms them all.
float strengthNow(float age)
{
    return smoothstep(0.0, 0.45, age) * (1.0 - smoothstep(WhirlLife * 0.6, WhirlLife, age)) * (1.0 - 0.92 * smoothstep(0.1, 0.85, BuildUp));
}

float eyeSquared(float age)
{
    return 0.0045 + 0.0035 * age;
}

// ---- The flow ----

// The steady stream round the disc.
float2 roundDisc(float2 at)
{
    float2 r = at - discAt();
    float squared = max(dot(r, r), Disc * Disc);
    float k = Disc * Disc / (squared * squared);
    return stream() * float2(1.0 - k * (r.x * r.x - r.y * r.y), -2.0 * k * r.x * r.y);
}

float2 turning(float2 r, float spin, float eye)
{
    return float2(-r.y, r.x) * (spin / (2.0 * PI) / (dot(r, r) + eye));
}

// What one whirl adds to the flow at a place; own leaves out its direct pull, for the whirl itself.
float2 whirlFlow(Whirl whirl, float2 at, bool own)
{
    float age = ageOf(whirl);
    float eye = eyeSquared(age);
    float spin = whirl.spin * strengthNow(age);
    float2 fromDisc = whirl.at - discAt();
    float2 mirrored = discAt() + fromDisc * (Disc * Disc / max(dot(fromDisc, fromDisc), Disc * Disc));
    float2 flow = turning(at - mirrored, -spin, eye * 0.5);
    if (!own)
    {
        // Specks drift in towards the eye a little, so it doesn't stay a bare hole.
        float2 r = at - whirl.at;
        flow += turning(r, spin, eye) - r * (0.55 * abs(spin) * eye / (dot(r, r) + eye));
    }

    return flow;
}

// How a speck moves round the middle of a roll in one frame, as a speed. It goes along the arc, because near the middle it
// turns so far in a frame that a straight step would throw it out, and further the slower the screen. The roll spreads
// all the same, by a set amount that doesn't depend on the frame rate.
float2 roundArc(float2 r, float turnRate, float dt)
{
    float angle = turnRate * dt;
    float spread = sqrt(1.0 + turnRate * turnRate * dt / 144.0);
    return (r * (cos(angle) * spread - 1.0) + float2(-r.y, r.x) * (sin(angle) * spread)) / dt;
}

// Nothing goes inside the disc.
float2 keepOut(float2 at, float margin)
{
    float2 r = at - discAt();
    float away = length(r);
    return away < Disc + margin ? discAt() + r * ((Disc + margin) / max(away, 1e-4)) : at;
}

// ---- Shedding whirls, and carrying them along ----

// With no beat to follow, a whirl still comes away this often, in seconds. A slow song's own beats must not be overtaken.
float unprompted()
{
    return SongMapped > 0.25 ? 1.6 : 0.85;
}

// How many whirls have come away without a beat to call for them (counted round to 240), and when the last one did.
float2 shedAlone(bool known)
{
    float3 kept = known ? readDot(Dots - 1) : 0.0;
    return float2(floor(saturate(kept.x) * 240.0 + 0.5), saturate(kept.y) * Clock);
}

bool dueAlone(bool known)
{
    return known && Beat < 0.02 && BuildUp < 0.05 && wrap(Time - shedAlone(known).y, Clock) > unprompted();
}

float shedCount(bool known)
{
    return wrap(wrap(BeatCount, 240.0) + shedAlone(known).x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
}

bool newWhirl(bool known)
{
    return known && (dueAlone(known) || abs(readDot(0).y * 240.0 - wrap(BeatCount, 240.0)) > 0.5);
}

Whirl nextWhirl(int i)
{
    bool known = remembered();
    Whirl me = readWhirl(i, known);
    float count = shedCount(known);
    bool newDrop = known && DropPulse > readDot(0).z + 0.3;
    // How many whirls until this one's place is used again.
    int turns = (int)((uint)(i - (int)wrap(count, (float)Whirls) + Whirls) % (uint)Whirls);

    if (newDrop && turns >= 9 && turns < 17)
    {
        // The drop: the whole length of the street breaks up at once.
        int k = turns - 9;
        float side = (k & 1) == 0 ? 1.0 : -1.0;
        me.at = discAt() + float2(Disc * 1.7 + k * 0.3, side * (0.14 + 0.035 * k));
        me.spin = -side * (0.8 + 0.04 * k);
        me.birth = clockNow();
    }
    else if (newWhirl(known) && turns == 0)
    {
        // One comes away from each side of the disc in turn, rolling the way the stream rubs past it.
        float side = wrap(count, 2.0) < 0.5 ? 1.0 : -1.0;
        me.at = discAt() + float2(Disc * 1.12, side * Disc * 0.72);
        me.spin = -side * (0.38 + 0.26 * Intensity + 0.14 * Bass);
        me.birth = clockNow();
    }
    else if (me.spin != 0.0)
    {
        float2 flow = roundDisc(me.at);
        [loop]
        for (int j = 0; j < Whirls; j++)
        {
            Whirl other = readWhirl(j, known);
            if (other.spin != 0.0)
            {
                flow += whirlFlow(other, me.at, j == i);
            }
        }

        float speed = length(flow);
        flow *= min(1.0, 2.0 / max(speed, 1e-4));
        me.at = keepOut(me.at + flow * min(DeltaTime, 0.05), 0.02);
        if (ageOf(me) > WhirlLife || me.at.x > Aspect + 0.9)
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
    else if (i == Dots - 1)
    {
        bool known = remembered();
        float2 alone = shedAlone(known);
        alone.x = wrap(alone.x + (dueAlone(known) ? 1.0 : 0.0), 240.0);
        alone.y = newWhirl(known) || !known ? clockNow() : alone.y;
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

// ---- The ink ----

float vsPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, so a quiet song shows as plainly as a loud one.
float vsLoud(float x)
{
    float sound = (vsPart(0.08) + vsPart(0.26) + vsPart(0.44) + vsPart(0.62)) * 0.25;
    return saturate((vsPart(x) - 0.62 * sound) / (0.6 * sound + 0.1));
}

// Some of the ink seeps out of the disc itself, from a stretch of its rim on either side, and it's this that fills the
// whirls: they're made of the liquid that has just slid past the disc.
bool fromDisc(uint id)
{
    return fixedRandom(id, 4.0) < 0.24;
}

// Which line a speck belongs to: 0 for the top one, 1 for the bottom one.
float lineOf(uint id)
{
    return (floor(fixedRandom(id, 1.0) * Lines) + 0.5) / Lines;
}

// Deep notes run past the disc and the high ones along the edges of the page.
float bandOf(float across)
{
    return 0.08 + 0.58 * abs(across * 2.0 - 1.0);
}

// data: x how loud its part of the music was as it was printed, y 1 once it has left the page
void Spawn(inout Particle particle, uint id)
{
    float across = lineOf(id);
    float left = -Aspect - 0.12;
    // Every speck sets off again about the same time after the last time, wherever it got to, so the ink always comes in
    // at the same rate. The time varies a little and they're set down along the last fifth of a second's way, off the
    // page, so that specks that set off in the same frame, or a frame when none did, never show as a band or a gap.
    float2 at = float2(left - stream() * 0.2 * random(id, 2.0), (across * 2.0 - 1.0) * 1.35 + (fixedRandom(id, 3.0) - 0.5) * 0.004);
    float gone = ParticleReset > 0.5 ? random(id, 8.0) : 0.0;
    at.x += gone * passage() * stream();
    particle.life = passage() * (1.0 - gone) - 0.3 * random(id, 9.0);
    particle.data = float4(ParticleReset > 0.5 ? 0.3 : vsLoud(bandOf(across)), 0.0, 0.0, 0.0);
    if (fromDisc(id))
    {
        float side = fixedRandom(id, 1.0) < 0.5 ? -1.0 : 1.0;
        float angle = (0.32 + 0.27 * random(id, 5.0)) * PI;
        at = discAt() + float2(cos(angle), side * sin(angle)) * (Disc + 0.006 + 0.004 * random(id, 6.0));
        at.x += 2.0 * stream() * min(DeltaTime, 0.05) * random(id, 2.0);
        particle.data.y = ParticleReset > 0.5 ? 1.0 : 0.0;
    }

    particle.position = float3(keepOut(at, 0.004), 0.0);
    particle.velocity = float3(stream(), 0.0, 0.0);
}

void Simulate(inout Particle particle, uint id)
{
    float dt = clamp(DeltaTime, 1e-4, 0.05);
    float2 at = particle.position.xy;
    bool known = remembered();
    float2 flow = roundDisc(at);
    float2 bend = 0.0;
    int count = particle.data.y > 0.5 ? 0 : Whirls;
    [loop]
    for (int i = 0; i < count; i++)
    {
        Whirl whirl = readWhirl(i, known);
        if (whirl.spin != 0.0)
        {
            flow += whirlFlow(whirl, at, false);
            float2 r = at - whirl.at;
            float age = ageOf(whirl);
            float turnRate = whirl.spin * strengthNow(age) / (2.0 * PI) / (dot(r, r) + eyeSquared(age));
            bend += roundArc(r, turnRate, dt) - float2(-r.y, r.x) * turnRate;
        }
    }

    float speed = length(flow);
    flow *= min(1.0, 3.0 / max(speed, 1e-4));
    particle.position.xy = keepOut(at + (flow + bend) * dt, 0.004);
    particle.velocity.xy = flow;
    if (particle.position.x > Aspect + 0.12 || abs(particle.position.y) > 1.8)
    {
        particle.data.y = 1.0;
    }
}

// The ripple each beat sends out from the disc: 1 on its crest, fading before the next. With no steady beat to keep pace
// with, it follows how far the last beat has faded.
float rippleAt(float2 at)
{
    float since = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    float crest = length(at - discAt()) - Disc - since * 1.7;
    return smoothstep(0.0, 0.08, since) * (1.0 - since) * exp(-crest * crest * 26.0);
}

Sprite Show(Particle particle, uint id)
{
    float across = lineOf(id);
    float side = across * 2.0 - 1.0;
    float loud = vsLoud(bandOf(across));
    float ripple = rippleAt(particle.position.xy);

    // Blue inks above the disc and red ones below, deepest beside it. What a speck carries is the light it takes away.
    float3 above = lerp(float3(0.02, 0.09, 0.5), float3(0.05, 0.5, 0.62), abs(side));
    float3 below = lerp(float3(0.85, 0.05, 0.04), float3(0.95, 0.5, 0.04), abs(side));
    float3 ink = side < 0.0 ? above : below;
    float strong = 1.0;
    if (fromDisc(id))
    {
        ink = fixedRandom(id, 1.0) < 0.5 ? float3(0.05, 0.04, 0.4) : float3(0.75, 0.02, 0.12);
        strong = 0.6;
    }

    float3 taken = -log(max(ink, 0.02)) * strong;

    Sprite sprite = (Sprite)0;
    sprite.position = particle.position.xy;
    sprite.streak = particle.velocity.xy * 0.006;
    float printed = particle.data.x;
    sprite.size = particle.data.y > 0.5 ? 0.0 : 1.35 + 1.6 * printed + 1.3 * ripple;
    sprite.colour = taken * (passage() / 6.8) * (0.21 + 0.16 * loud + 0.1 * BeatSwell + 0.16 * ripple) * saturate(particle.life);
    return sprite;
}

float3 Render(float2 uv, float2 p)
{
    int2 spot = (int2)(uv * Resolution) - firstDot();
    float3 colour;
    if (spot.x >= 0 && spot.x < DotsAcross && spot.y >= 0 && spot.y < Dots / DotsAcross)
    {
        colour = rememberDot(spot.y * DotsAcross + spot.x);
    }
    else
    {
        // Warm paper with a faint grain, and the ink soaked into it.
        float grain = noise(p * 190.0) * 0.6 + noise(p * 60.0) * 0.4;
        float3 paper = float3(1.08, 0.99, 0.83) * (0.95 + 0.07 * grain) * (1.0 - 0.09 * dot(p, p) / (1.0 + Aspect * Aspect));
        // Every picture is dimmed in a build-up and lit up at the drop. On a page this pale that's a white flash, so the
        // paper leans the other way.
        paper *= (1.0 + 0.3 * BuildUp) * (1.0 - 0.34 * DropPulse);
        colour = paper * exp(-particles(uv));

        float away = length(p - discAt()) - Disc;
        float edge = saturate(0.5 - away / (pixelSize() * 1.5));
        // The disc is black, with a thin ring near its rim that swells on the beat.
        float ring = exp(-pow(abs(away + 0.022) / 0.0035, 2.0));
        float3 disc = float3(0.0008, 0.0008, 0.001) + float3(0.9, 0.22, 0.06) * ring * (0.12 + 0.9 * BeatSwell);
        colour = lerp(colour, disc, edge);
    }

    return colour;
}
