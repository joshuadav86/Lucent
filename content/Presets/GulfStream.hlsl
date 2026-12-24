// Name: Gulf Stream
// Warm and cold currents seen from high above, as if by satellite: rust and ochre water folds into petrol blue,
// every edge frayed into fine combed feathers that glow where the two meet, while a long blade of light lies across
// the sea. The blade is the music, bass at the left round to treble at the right, and every beat sends a pulse
// running along it and a tide of light rolling out through the feathered edges. Warm edges glow with the bass and
// cold ones with the treble. The water trades its colours every sixteen beats, its feathers grow longer through a
// build-up, and it floods with light on the drop.
// Family: Organic
// Tags: Water, Colourful
// Added: 2026-12-23 17:00

static float GsSound;                   // how loud the music is just now, taken across all its parts
static float GsParts[9];                // how loud each of nine parts is, deep bass first

// Listens to the music once, for the whole picture. The high notes are made up to stand level with the low ones.
void gsListen()
{
    GsSound = 0.0;
    [unroll]
    for (int i = 0; i < 9; i++)
    {
        float x = 0.04 + 0.08 * i;
        GsParts[i] = spectrum(x) * (1.0 + 0.9 * x);
        GsSound += GsParts[i] / 9.0;
    }
}

// How loud part i (1 to 7) is, judged against the music as a whole, so a quiet song shows as plainly as a loud one.
// It listens to its neighbours too and answers gently, so the light swells and never jitters.
float gsLoud(int i)
{
    float heard = (GsParts[i - 1] + GsParts[i] + GsParts[i + 1]) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.55 * GsSound) / (0.8 * GsSound + 0.12)));
}

// How loud the music is along the blade of light, bass at the left round to treble at the right (across is -1 to 1).
// The seven parts blend smoothly into each other, so the light has no streaks in it.
float gsAlong(float across)
{
    float at = saturate(across * 0.5 + 0.5) * 6.0;
    float total = 0.0;
    float weight = 0.0;
    [unroll]
    for (int i = 0; i < 7; i++)
    {
        float close = exp(-(at - i) * (at - i) * 1.8);
        total += close * gsLoud(i + 1);
        weight += close;
    }
    return total / weight;
}

// Smooth noise whose pattern repeats every 256, so the finest strands stay fine however far the currents drift.
float gsNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    float2 u = f * f * (3.0 - 2.0 * f);
    float2 low = wrap(i, 256.0);
    float2 high = wrap(i + 1.0, 256.0);
    return lerp(lerp(hash(low), hash(float2(high.x, low.y)), u.x), lerp(hash(float2(low.x, high.y)), hash(high), u.x), u.y);
}

// Where the currents have carried a spot of water: a few eddies, each smaller than the last, stirred one into another.
float2 gsCarried(float2 p)
{
    float2 q = p * 0.75 + float2(9.0 * sin(Time * 0.0073), 8.0 * cos(Time * 0.0057));
    float reach = 0.7;
    float tight = 1.15;
    [unroll]
    for (int i = 0; i < 4; i++)
    {
        q += reach * sin(q.yx * tight + float2(0.0, 1.7) + i * 2.3 + Time * (0.085 + 0.02 * i) * float2(1.0, -0.8));
        q = float2(0.6 * q.x - 0.8 * q.y, 0.8 * q.x + 0.6 * q.y);
        reach *= 0.5;
        tight *= 1.7;
    }
    return q;
}

// Fine strands lying along the current: noise pulled out long in one direction, in seven sizes. About -0.5 to 0.5.
// pixel is how much water one screen pixel covers: strands too fine to show there fade out instead of shimmering.
float gsStrands(float2 q, float2 pixel)
{
    float2 s = q * float2(8.0, 1.15);
    float2 grain = pixel * float2(8.0, 1.15);
    float total = 0.0;
    float size = 0.45;
    [unroll]
    for (int i = 0; i < 7; i++)
    {
        total += size * (gsNoise(s) - 0.5) * smoothstep(1.1, 0.35, max(grain.x, grain.y));
        s = s * float2(2.1, 1.7) + float2(13.7, 5.1) + 0.9 * total;
        grain *= float2(2.1, 1.7);
        size *= 0.66;
    }
    return total;
}

// How warm the water is, before its edges fray: broad pools of warm and cold.
float gsPools(float2 q)
{
    return 0.65 * noise(q * 0.8 + 3.1) + 0.35 * noise(q * 1.9 + float2(8.3, 1.9));
}

// Three waters that take turns: petrol blue and rust, violet and coral, sea green and amber.
float3 gsStop(int which, float set)
{
    float3 a = which == 0 ? float3(0.004, 0.022, 0.12) : (which == 1 ? float3(0.02, 0.13, 0.27) : (which == 2 ? float3(0.15, 0.25, 0.26) : (which == 3 ? float3(0.42, 0.26, 0.10) : (which == 4 ? float3(0.42, 0.10, 0.015) : float3(0.09, 0.006, 0.05)))));
    float3 b = which == 0 ? float3(0.035, 0.008, 0.13) : (which == 1 ? float3(0.12, 0.07, 0.36) : (which == 2 ? float3(0.27, 0.20, 0.33) : (which == 3 ? float3(0.48, 0.20, 0.19) : (which == 4 ? float3(0.46, 0.05, 0.07) : float3(0.02, 0.01, 0.11)))));
    float3 c = which == 0 ? float3(0.002, 0.04, 0.06) : (which == 1 ? float3(0.01, 0.19, 0.17) : (which == 2 ? float3(0.16, 0.27, 0.19) : (which == 3 ? float3(0.44, 0.31, 0.06) : (which == 4 ? float3(0.40, 0.14, 0.005) : float3(0.10, 0.012, 0.012)))));
    return set < 1.0 ? lerp(a, b, set) : (set < 2.0 ? lerp(b, c, set - 1.0) : lerp(c, a, set - 2.0));
}

// The colour of water by its warmth: 0 cold and deep, 1 hot. It is dark at both ends and pale in the middle.
float3 gsWater(float t, float set)
{
    float3 c = lerp(gsStop(0, set), gsStop(1, set), smoothstep(0.08, 0.3, t));
    c = lerp(c, gsStop(2, set), smoothstep(0.28, 0.46, t));
    c = lerp(c, gsStop(3, set), smoothstep(0.48, 0.64, t));
    c = lerp(c, gsStop(4, set), smoothstep(0.62, 0.8, t));
    return lerp(c, gsStop(5, set), smoothstep(0.8, 0.98, t));
}

// The glow where feathered edges meet the water round them, for the cold side (0) and the warm side (1).
float3 gsGlow(float warm, float set)
{
    float3 cold = set < 1.0 ? lerp(float3(0.25, 0.95, 1.35), float3(0.75, 0.5, 1.6), set) : (set < 2.0 ? lerp(float3(0.75, 0.5, 1.6), float3(0.25, 1.3, 0.85), set - 1.0) : lerp(float3(0.25, 1.3, 0.85), float3(0.25, 0.95, 1.35), set - 2.0));
    float3 hot = set < 1.0 ? lerp(float3(1.5, 0.9, 0.35), float3(1.6, 0.62, 0.5), set) : (set < 2.0 ? lerp(float3(1.6, 0.62, 0.5), float3(1.45, 1.05, 0.2), set - 1.0) : lerp(float3(1.45, 1.05, 0.2), float3(1.5, 0.9, 0.35), set - 2.0));
    return lerp(cold, hot, warm);
}

float3 Render(float2 uv, float2 p)
{
    gsListen();

    // How far through the beat the music is. With no steady beat to follow, it goes by how far the last one has faded.
    float since = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.0);

    // The blade of light: a long slow curve that rocks gently, and how far this spot is from it.
    float across = p.x / Aspect;
    float bend = 1.5 * p.x + wrap(Time * 0.23, 2.0 * PI);
    float bladeY = 0.16 * sin(bend) + 0.05 * sin(2.3 * across + Time * 0.9) + 0.05 * sin(0.6 * p.x - Time * 0.11);
    float slope = 0.24 * cos(bend);
    float off = abs(p.y - bladeY) / sqrt(1.0 + slope * slope);

    // Each beat sends a tide out from the blade. It starts and ends gently, so nothing snaps.
    float front = off - since * 1.5;
    float tide = exp(-front * front * 7.0) * smoothstep(0.0, 0.15, since) * (1.0 - since);
    float strain = max(BuildUp, DropPulse);

    // The water: its strands, and the pools whose edges fray along them.
    float2 q = gsCarried(p);
    float2 pixel = fwidth(q);
    float strands = gsStrands(q, pixel);
    float fray = 1.5 + 0.9 * strain;
    float pools = gsPools(q + float2(0.1 * strands, fray * strands + 0.05 * tide));
    float warmth = saturate((pools - 0.5) * 1.75 + 0.48 + 0.12 * strands);

    // Every sixteen beats the water takes its next colours, spreading out from the blade.
    float turns = wrap(BeatGlide, 4080.0) / 16.0;
    float set = floor(turns) + smoothstep(0.0, 1.0, saturate((frac(turns) - 0.8 - 0.05 * off) / 0.13));
    set = wrap(set, 3.0);

    float bass = gsLoud(1);
    float highs = gsLoud(7);
    float3 c = gsWater(warmth, set) * (1.0 + 1.1 * strands);
    float coldEdge = (warmth - 0.3) * 24.0;
    float hotEdge = (warmth - 0.68) * 24.0;
    float coldRim = exp(-coldEdge * coldEdge);
    float hotRim = exp(-hotEdge * hotEdge);
    // The glowing edges break into filaments that follow the strands, where there is room to see them.
    float threads = 0.5 + 0.5 * cos(strands * 40.0 + warmth * 50.0);
    float lace = lerp(0.75, 0.3 + 1.2 * threads * threads, smoothstep(0.035, 0.012, max(pixel.x, 0.3 * pixel.y)));
    c += gsGlow(0.0, set) * coldRim * lace * (0.3 + 0.85 * highs + 1.3 * tide);
    c += gsGlow(1.0, set) * hotRim * lace * (0.3 + 0.85 * bass + 1.3 * tide + 0.4 * DropPulse);

    // The blade of light itself: each part of its length shines with its own part of the music.
    float loud = gsAlong(across);
    float run = abs(across) - since * 1.25;
    float pulse = exp(-run * run * 22.0) * smoothstep(0.0, 0.1, since) * (1.0 - since);
    float power = 0.4 + 1.0 * loud + 0.8 * pulse + 0.35 * DropPulse;
    float width = (0.016 + 0.018 * pulse + 0.015 * DropPulse) * (1.0 - 0.45 * BuildUp);
    float core = exp(-off * off / (width * width));
    float halo = exp(-off / (0.05 + width * 3.5));
    // It lights the water it crosses, so it takes the water's colour, and is pale only along its middle.
    float3 light = c * 2.2 + gsGlow(warmth, set) * 0.35;
    c += light * halo * power * 0.9 + lerp(gsGlow(warmth, set), float3(1.2, 1.2, 1.2), 0.3) * core * power * 1.5;
    return c;
}
