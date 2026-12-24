// Name: Slipstream
// A fast, level flight down an endless hall of floating glass, sheet behind sheet of see-through panes streaming past
// on every side, with trains of amber light racing between them toward a glow at the far end. Every pane listens to
// its own part of the music and lights up with it; on each beat a gate of light runs away down the hall, catching the
// edges of the panes as it goes; the trains burn hotter with the bass. A build-up draws the walls in close, and the
// drop throws them wide open. The glass drifts from sea blue and amber to violet and rose, then green and gold.
// Family: Fly-through
// Tags: 3D, Colourful, Intense, Geometric
// Added: 2026-12-23 17:20

static const float SlZoom = 1.15;       // how wide the view is
static const float SlFlown = 384.0;     // the hall repeats after this far, so the distance flown can wrap unseen
static float SlSound;                   // how loud the music is just now, taken across all its parts
static float4 SlHeard;                  // how strongly four parts of it are playing, bass to treble
static float SlTravel;                  // how far the flight has gone
static float SlGate;                    // how far down the hall the beat's gate of light has run
static float SlGateLit;                 // and how bright it still is
static float3 SlCool, SlPale, SlWarm;   // the glass, the glass when it's lit, and the trains

// One part of the music, with the high notes made up to stand level with the low ones.
float slPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the whole, from a broad part of it, answered gently.
float slLoud(float x)
{
    float heard = (slPart(x - 0.035) + slPart(x) + slPart(x + 0.035)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.5 * SlSound) / (0.95 * SlSound + 0.12)));
}

// How much of a pixel `wide` across, centred on x, lies between a and b.
float slCover(float x, float a, float b, float wide)
{
    return saturate((min(x + 0.5 * wide, b) - max(x - 0.5 * wide, a)) / wide);
}

// One layer of panes on a sheet, at most one to a cell. at: where on the sheet (along the hall, across it); size: the
// cells; wide: a pixel's size there; key: a number for the layer; share: how many of the cells hold a pane.
// Comes back with the light of the pane (rgb) and how much it hides (a).
float4 slPanes(float2 at, float2 size, float2 wide, float key, float share)
{
    float2 id = floor(at / size);
    float2 local = at - id * size;
    float2 own = float2(wrap(id.x, SlFlown / size.x), id.y + 40.0) + key * float2(17.0, 31.0);
    float pick = hash(own + 0.37);

    // Most cells hold no pane: only one too small to make out still adds its share of the layer's average.
    float far = saturate(max(wide.x / size.x, wide.y / size.y) * 1.6 - 0.5);
    float has = step(pick, share);
    float4 result = 0.0;
    [branch]
    if (far >= 1.0)
    {
        // All of them too small: the light and the cover of a layer of panes, averaged over every kind of pane.
        float loud = dot(SlHeard, float4(0.3, 0.25, 0.25, 0.2));
        float plain = 0.05 + 0.28 * loud;
        float vivid = 0.16 + 1.25 * loud;
        float pale = (0.25 + 0.75 * loud) * (0.25 * plain + vivid / 7.0);
        result.rgb = (SlCool * (plain + 0.25 * vivid - pale) + SlPale * pale) * share * 0.33;
        result.a = share * 0.33 * 0.32;
    }
    else if (has + far > 0.0)
    {
        float tone = hash(own * 1.31 + 5.1);
        float part = hash(own * 0.77 + 9.7);

        // The pane's place in its cell, clear of the cell's edges; it slides a little to and fro in its own time.
        float2 span = size * float2(0.35 + 0.5 * tone, 0.3 + 0.5 * part);
        float2 slide = 0.5 + 0.5 * sin(Time * (0.25 + 0.3 * pick) + float2(40.0 * tone, 30.0 * part));
        float2 low = size * 0.07 + (size * 0.86 - span) * slide;
        float2 high = low + span;
        float inside = slCover(local.x, low.x, high.x, wide.x) * slCover(local.y, low.y, high.y, wide.y);
        float here = lerp(has * inside, share * 0.33, far);

        // Its edges, a fine bright line inside the rim.
        float2 toEdge = min(local - low, high - local);
        float2 line2 = max(float2(0.018, 0.012), wide);
        float2 rims = saturate(1.0 - abs(toEdge) / line2) * float2(0.018, 0.012) / line2;
        float rim = max(rims.x, rims.y) * has * step(-line2.x, toEdge.x) * step(-line2.y, toEdge.y) * (1.0 - far);

        // Each pane listens to one of the four parts of the music.
        float loud = part < 0.3 ? SlHeard.x : (part < 0.55 ? SlHeard.y : (part < 0.8 ? SlHeard.z : SlHeard.w));
        float rare = tone * tone * tone;

        // A star of light at one corner of the brighter panes.
        float2 fromCorner = abs(local - float2(low.x, high.y)) / (0.02 + wide * 1.2);
        float star = exp(-fromCorner.x * 0.35 - fromCorner.y * 3.0) + exp(-fromCorner.x * 3.0 - fromCorner.y * 0.35);
        float2 margin = saturate(min(local, size - local) / (size * 0.07));
        star *= margin.x * margin.y * has * rare * (1.0 - far) * (0.3 + 1.6 * loud);

        [branch]
        if (here > 0.0)
        {
            // Long reflections lying along the glass.
            float2 streaks = float2(at.x * 0.125 + 7.0 * tone, local.y * 9.0 / size.y + 60.0 * tone);
            float sheen = lerp(0.55 + 0.9 * noise(float2(wrap(streaks.x, 48.0), streaks.y)), 1.0, saturate(wide.y * 6.0 / size.y));
            float shine = 0.05 + 0.16 * rare + (0.28 + 1.25 * rare) * loud;
            result.rgb = lerp(SlCool, SlPale, saturate((0.25 + 0.75 * loud) * rare)) * shine * sheen * here;
        }

        result.rgb += lerp(SlCool, SlPale, 0.5) * rim * (0.2 + 0.9 * loud) + SlPale * star;
        result.a = here * (0.22 + 0.4 * rare);
    }

    return result;
}

// The trains of light on a sheet: bright heads with long tails, each in a lane of its own.
float3 slTrains(float2 at, float2 wide, float key, float laneWide)
{
    float lane = floor(at.y / laneWide);
    float own = hash(float2(lane + 60.0, key * 13.0 + 2.0));
    float across = at.y - (lane + 0.3 + 0.4 * own) * laneWide;
    float gap = own < 0.5 ? 16.0 : 32.0;
    float along = at.x + wrap(Time * (own < 0.4 ? -9.0 : 3.0 + 8.0 * own), SlFlown) + own * 90.0;
    float car = floor(along / gap);
    float in01 = along / gap - car;
    in01 = own < 0.4 ? 1.0 - in01 : in01;
    float luck = hash(float2(wrap(car, SlFlown / gap), lane + 60.0) + key * 7.0);

    // Its tail thins out behind the head.
    float tail = smoothstep(0.0, 0.02, in01) * exp(-in01 * (3.0 + 6.0 * luck)) * step(luck, 0.45);
    float heat = tail * (0.4 + 1.5 * SlHeard.x);
    float3 light = 0.0;

    // Nothing to work out between the lanes, or where no train is passing.
    [branch]
    if (heat * exp(-abs(across) / (0.11 + wide.y)) > 0.003)
    {
        // A train is a bundle of fine glowing threads, beaded with lights, with a brighter one through the middle.
        float run = wrap(along, SlFlown);
        float bundle = exp(-abs(across) / (0.05 + wide.y)) * 0.05 / (0.05 + wide.y);
        float2 weave = float2(run * 2.0, across * 85.0 + lane * 9.0 + key);
        float threads = noise(weave) * noise(float2(run * 3.0, weave.y * 0.6));
        threads = lerp(threads * threads * 9.0, 0.8, saturate(wide.y * 60.0 - 0.3));
        float thin = max(0.006, 0.8 * wide.y);
        float core = exp(-across * across / (thin * thin)) * 0.006 / thin * (0.4 + 1.2 * noise(float2(run * 2.0, lane)));

        // Here and there a post of light stands across it.
        float post = floor(run);
        float at01 = run - post - 0.5;
        float slim = max(0.012, wide.x);
        float posts = step(hash(float2(post, lane + key)), 0.3) * exp(-at01 * at01 / (slim * slim)) * 0.012 / slim
                    * exp(-abs(across) / 0.11);

        // Red where it's faint, through amber to pale gold where it's hot.
        float power = heat * (threads * bundle * 1.5 + core * 5.0 + posts * 2.4 + bundle * 0.16);
        float3 dim = float3(SlWarm.r, SlWarm.g * 0.45, SlWarm.b);
        light = lerp(dim, SlWarm, saturate(power * 1.4)) * power + float3(0.7, 0.6, 0.42) * max(power - 0.7, 0.0) * 0.8;
    }

    return light;
}

// Everything on one sheet: the light it gives (rgb) and how much it hides (a). at.x along the hall, at.y across.
float4 slSheet(float2 at, float2 wide, float depth, float key, bool wall)
{
    float2 hall = float2(at.x + SlTravel, at.y);
    float4 sum = slPanes(hall, wall ? float2(3.2, 0.95) : float2(4.0, 0.7), wide, key, 0.34);
    float4 more = slPanes(hall + float2(3.0, 0.4), float2(6.4, 0.22), wide, key + 11.0, 0.2);
    sum.rgb += more.rgb * 0.8;
    sum.a = 1.0 - (1.0 - sum.a) * (1.0 - more.a);
    more = slPanes(hall + float2(1.0, 0.1), float2(0.8, 0.36), wide, key + 23.0, 0.16);
    sum.rgb += more.rgb * 0.9;
    sum.a = 1.0 - (1.0 - sum.a) * (1.0 - more.a);

    // The beat's gate of light, sliding down the hall in the glass's own colour.
    float gate = (depth - SlGate) / (0.8 + 0.12 * SlGate);
    sum.rgb *= 1.0 + 2.6 * SlGateLit * exp(-gate * gate);

    sum.rgb += slTrains(hall, wide, key, wall ? 0.8 : 1.1);
    return sum;
}

float3 Render(float2 uv, float2 p)
{
    SlSound = 0.0;
    [unroll]
    for (int part = 0; part < 6; part++)
        SlSound += slPart(0.08 + 0.12 * part) / 6.0;
    SlHeard = float4(slLoud(0.1), slLoud(0.28), slLoud(0.48), slLoud(0.7));
    SlTravel = wrap(Time * 5.0, SlFlown);

    float since = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    SlGate = 1.6 + 24.0 * since * (0.35 + 0.65 * since);
    // With no steady beat to follow, the next one can come early, so the gate is gone sooner.
    float gone = SongMapped > 0.25 ? 1.0 : 0.5;
    SlGateLit = smoothstep(0.0, 0.32 * gone, since) * (1.0 - smoothstep(0.45 * gone, gone, since)) * (0.6 + 0.6 * Intensity);

    // The colours wander round three moods in three minutes.
    float mood = Time / 60.0;
    float3 turn = saturate(1.0 - abs(wrap(mood + float3(1.0, 0.0, 2.0) + 0.5, 3.0) - 1.5));
    turn = turn * turn * (3.0 - 2.0 * turn);
    turn /= turn.x + turn.y + turn.z;
    SlCool = turn.x * float3(0.05, 0.5, 0.72) + turn.y * float3(0.3, 0.16, 0.85) + turn.z * float3(0.03, 0.55, 0.36);
    SlPale = turn.x * float3(0.5, 1.15, 1.3) + turn.y * float3(1.15, 0.72, 1.35) + turn.z * float3(0.6, 1.3, 0.95);
    SlWarm = turn.x * float3(1.5, 0.52, 0.08) + turn.y * float3(1.5, 0.28, 0.42) + turn.z * float3(1.5, 0.75, 0.1);

    // Looking straight down the hall; only the far end wanders, very slowly.
    float2 q = p - float2(0.3 * sin(Time * 0.045 + 0.8) * min(Aspect, 1.8), 0.12 * sin(Time * 0.061));
    float2 aim = max(abs(q), 0.0015);
    float2 side = float2(q.x < 0.0 ? 1.0 : 0.0, q.y < 0.0 ? 1.0 : 0.0);
    float pixel = pixelSize();

    // A build-up draws the hall in; the drop lets it spring open. Only a mapped song's drop is sure to follow on from
    // its build-up at full strength, so for sound followed by ear the walls stay put.
    float mapped = step(0.75, SongMapped);
    float build = BuildUp * mapped;
    float drop = saturate(DropPulse) * mapped;
    float squeeze = max(build * build, pow(drop, 4.0));
    float opened = drop * (1.0 - pow(drop, 4.0));
    float room = 1.0 - 0.4 * squeeze + 0.5 * opened;

    // Walls on one side and floor or ceiling on the other: take the sheets in turn, nearest first.
    float3 colour = 0.0;
    float clear = 1.0;
    int sheets = Quality < 0.5 ? 6 : 8;     // each side, one behind the other
    int walls = 0;
    int floors = 0;
    [loop]
    for (int i = 0; i < 2 * sheets; i++)
    {
        float2 off = float2(0.85 + 0.34 * walls + 0.05 * walls * walls, 0.55 + 0.24 * floors + 0.04 * floors * floors) * room;
        float2 depths = off * SlZoom / aim;
        bool wall = floors >= sheets || (walls < sheets && depths.x < depths.y);
        float depth = wall ? depths.x : depths.y;
        float2 at;
        float2 wide;
        float key;
        if (wall)
        {
            at = float2(depth, q.y * depth / SlZoom);
            wide = pixel * depth * float2(1.0 / aim.x, (1.0 + aim.y / aim.x) / SlZoom);
            key = walls + 20.0 * side.x;
            walls++;
        }
        else
        {
            at = float2(depth, q.x * depth / SlZoom);
            wide = pixel * depth * float2(1.0 / aim.y, (1.0 + aim.x / aim.y) / SlZoom);
            key = 50.0 + floors + 20.0 * side.y;
            floors++;
        }

        float4 sheet = slSheet(at, wide, depth, key, wall);
        // Past the corner where wall meets floor a sheet only shows faintly, so the hall keeps its shape.
        float past = abs(at.y) / ((wall ? 0.55 : 0.85) * room);
        sheet *= lerp(1.0, 0.22, smoothstep(1.0, 1.5, past)) * (wall ? 1.0 : 0.75);
        // Sheets thin out with distance, and right in front of the eye.
        float seen = exp(-depth * 0.045) * smoothstep(0.25, 1.1, depth);
        colour += sheet.rgb * clear * seen;
        clear *= 1.0 - sheet.a * seen;
        if (clear < 0.02)
            break;
    }

    // The glow at the far end, and the haze it lights.
    float reach = length(q * float2(0.75, 1.3));
    float3 glowing = SlWarm * 0.9 + float3(0.35, 0.4, 0.35);
    colour += glowing * (exp(-reach * 9.0) * (0.9 + 0.9 * SlHeard.x) + exp(-reach * 2.6) * 0.1) * (0.35 + 0.65 * clear);
    colour += SlCool * 0.035;

    // Bright places keep their colour instead of burning out to white.
    colour /= 1.0 + 0.16 * max(colour.r, max(colour.g, colour.b));
    return colour * (1.0 - 0.4 * dot(uv - 0.5, uv - 0.5));
}
