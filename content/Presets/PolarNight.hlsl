// Name: Polar Night
// The northern lights over a frozen mountain lake, seen from the shore with your head tipped back. Three great
// curtains hang across the sky, folded like drapes and made of countless fine upright rays, green along the hem
// and violet or red at the top, over a snowy range they light, and the black ice holds them in a dim, cracked
// mirror. The lights dance with the music: the near curtain burns with the bass, the middle one with the mids,
// and the far one with the treble; on every beat a flush of light runs out along each hem from the middle of the
// sky; the rays rise and dip in a wave that passes once a beat; and the folds sway once a bar. Quiet passages
// leave a low band of light, loud ones send the rays towering, a build-up gathers them down into a bright hem,
// and the drop throws them to the top of the sky. The colours turn every eight beats.
// Family: Cosmic
// Tags: 3D, Colourful, Calm, Space
// Added: 2026-12-16 09:30

static const float PnPitch = 0.3;       // how far the head is tipped back
static const float PnHem = 0.75;        // how high the curtains' lower edges hang above the eye
static const float PnTop = 2.6;         // the tallest a ray can stand above the hem
static const float PnGap = 1.6;         // how far apart the curtains hang
static const int PnCurtains = 3;

static float PnSound;                   // how loud the music is just now, across all its parts
static float PnSince;                   // 0..1 through the current beat
static float PnFollow;                  // 1 while a beat is followed, 0 with none
static float PnReach;                   // how tall the rays stand just now
static float PnGather;                  // 0..1 through a build-up
static float PnBurst;                   // rises and fades after a drop
static float3 PnBody;                   // the curtains' colours just now: the body,
static float3 PnFringe;                 // the hem,
static float3 PnCrown;                  // and the tops of the rays
static float3 PnHeard;                  // how loud each curtain's part of the music is

// One part of the music, with the high notes made up to stand level with the low ones.
float pnPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, from a broad part of it, answered gently.
float pnLoud(float x)
{
    float heard = (pnPart(x - 0.04) + pnPart(x) + pnPart(x + 0.04)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.6 * PnSound) / (0.8 * PnSound + 0.15)));
}

// The three colours of colour set `n`.
void pnSet(float n, out float3 body, out float3 fringe, out float3 crown)
{
    float pick = wrap(n, 4.0);
    body = float3(0.12, 1.5, 0.42);
    fringe = float3(1.5, 0.3, 0.85);
    crown = float3(0.55, 0.28, 1.5);
    if (pick > 0.5)
    {
        body = float3(0.08, 1.3, 0.95);
        fringe = float3(1.45, 0.22, 1.2);
        crown = float3(0.2, 0.42, 1.6);
    }
    if (pick > 1.5)
    {
        body = float3(0.25, 1.5, 0.32);
        fringe = float3(1.5, 0.5, 0.5);
        crown = float3(1.5, 0.16, 0.3);
    }
    if (pick > 2.5)
    {
        body = float3(0.3, 0.75, 1.6);
        fringe = float3(1.5, 0.3, 0.7);
        crown = float3(0.15, 1.3, 0.6);
    }
}

// How far curtain k lies beyond the ground point q (negative in front of it), and how steeply its line turns
// there. All three share the big slow bend, as auroral arcs do, so they never run into each other; the smaller
// folds drift by themselves and sway gently once a bar while a beat is followed.
float pnAway(float2 q, float k, out float slope)
{
    float sway = 0.15 * PnFollow * sin(2.0 * PI * BarPhase + 0.4 * q.x);
    float a = q.x * 0.21 + Time * 0.045;
    float b = q.x * 0.57 - Time * 0.07 + k * 4.7;
    float c = q.x * 1.55 + Time * 0.16 + k * 1.3 + 1.4 * sin(b) + sway;
    slope = 0.85 * 0.21 * cos(a) + 0.42 * 0.57 * cos(b) + 0.19 * (1.55 + 0.8 * cos(b)) * cos(c);
    return q.y - (2.3 + PnGap * k + 0.85 * sin(a) + 0.42 * sin(b) + 0.19 * sin(c));
}

// The light of curtain k where a ray crosses it at ground point q, a height h above the eye, while running
// along the ground in direction g.
float3 pnCrossing(float2 q, float h, float2 g, float k)
{
    float slope;
    pnAway(q, k, slope);
    float2 across = float2(-slope, 1.0) / sqrt(1.0 + slope * slope);
    // A curtain seen side-on is seen through more of its depth, so it shines brighter at its folds.
    float depth = 1.0 / max(abs(dot(g, across)), 0.4);
    float far = length(float3(q, h));

    // The rays: fine upright streaks drifting along the curtain, in brighter and dimmer stretches. The finest
    // fade into their mean far off, where they would crawl.
    float way = k == 1.0 ? -1.0 : 1.0;
    float fine = noise(float2(q.x * 16.0 + way * Time * 0.35 + k * 31.0, Time * 0.25 + k * 7.0));
    fine = lerp(0.5, fine, saturate(1.6 - 0.1 * far));
    float mid = noise(float2(q.x * 4.5 - way * Time * 0.18 + k * 17.0, Time * 0.12 + k * 5.0));
    float broad = noise(float2(q.x * 0.9 - way * Time * 0.08 + k * 11.0, Time * 0.05 + k * 3.0));
    float rays = saturate(0.55 * fine * fine + 0.45 * mid + 0.6 * broad - 0.25);

    // A wave of taller rays passes along the curtain once a beat while a beat is followed.
    float wave = 0.5 + 0.5 * sin(2.0 * PI * BeatPhase - way * q.x * 0.9 + k * 2.0);
    float reach = PnReach * (0.25 + 1.3 * rays) * (0.8 + 0.4 * lerp(0.5, wave, PnFollow) * Intensity);
    float hem = PnHem + 0.07 + 0.07 * sin(q.x * 1.1 + k * 2.0 + Time * 0.1);
    float u = (h - hem) / reach;
    if (u < -0.12 || u > 1.4)
        return 0.0;
    float body = smoothstep(-0.12, 0.06, u) * exp(-1.5 * max(u, 0.0)) * smoothstep(1.4, 0.7, u);

    // On each beat a flush of light runs out along the hem from the middle of the sky.
    float ran = abs(q.x) - 7.5 * PnSince;
    float flush = exp(-ran * ran * 0.9) * smoothstep(0.0, 0.16, PnSince) * (1.0 - PnSince) * (1.0 - PnSince);

    float heard = k == 0.0 ? PnHeard.x : (k == 1.0 ? PnHeard.y : PnHeard.z);
    float bright = 0.33 + 0.75 * heard + 0.5 * PnGather + 0.6 * PnBurst;

    float3 tint = lerp(PnBody, PnCrown, smoothstep(0.12, 0.75, u));
    tint = lerp(tint, PnFringe, (1.0 - smoothstep(-0.04, 0.1, u)) * (0.35 + 0.45 * PnGather));
    tint += PnFringe * flush * 0.9 * exp(-9.0 * max(u, 0.0));
    tint *= 1.0 + 0.7 * flush;

    return tint * (body * bright * (0.45 + 0.55 * rays) * depth * 0.55 * exp(-0.09 * far));
}

// The light of the curtains along a ray: walk out along the ground under it, over only the stretch where each
// curtain can be, and light each curtain it crosses.
float3 pnCurtainLight(float3 d)
{
    float flat = length(d.xz);
    float2 g = d.xz / flat;
    float rise = max(d.y, 1e-3) / flat;
    if (g.y < 0.05)
        return 0.0;

    // Where the ray is at the curtains' heights.
    float s0 = PnHem / rise;
    float s1 = min((PnHem + PnTop) / rise, 18.0);
    int steps = qualitySteps(10);
    float3 light = 0.0;

    [loop]
    for (int n = 0; n < PnCurtains; n++)
    {
        float k = n;
        // Each curtain's line stays between these distances beyond the eye.
        float from = max(s0, (0.84 + PnGap * k) / g.y);
        float to = min(s1, (3.76 + PnGap * k) / g.y);
        if (from >= to)
            continue;

        float ds = (to - from) / steps;
        float slope;
        float before = pnAway(g * from, k, slope);
        [loop]
        for (int i = 1; i <= steps; i++)
        {
            float s = from + ds * i;
            float now = pnAway(g * s, k, slope);
            if (before * now <= 0.0)
            {
                // Close in on the crossing: halve twice, then go straight to it.
                float lo = s - ds, hi = s;
                float vlo = before, vhi = now;
                [unroll]
                for (int r = 0; r < 2; r++)
                {
                    float m = 0.5 * (lo + hi);
                    float vm = pnAway(g * m, k, slope);
                    if (vlo * vm <= 0.0)
                    {
                        hi = m;
                        vhi = vm;
                    }
                    else
                    {
                        lo = m;
                        vlo = vm;
                    }
                }
                float at = lerp(lo, hi, saturate(vlo / (vlo - vhi + 1e-6)));
                light += pnCrossing(g * at, at * rise, g, k);
            }
            before = now;
        }
    }

    return light;
}

// Smooth noise along a line, for the mountains' outlines.
float pnNoise1(float x)
{
    float i = floor(x);
    float f = frac(x);
    return lerp(hash(float2(i, 3.7)), hash(float2(i + 1.0, 3.7)), f * f * (3.0 - 2.0 * f));
}

// How high the mountains stand at a bearing: x the far range, y the near hills.
float2 pnRidge(float bearing)
{
    float x = bearing * 2.4 + 3.0;
    float far = 0.04 + 0.12 * (0.55 * pnNoise1(x) + 0.3 * pnNoise1(x * 2.3 + 5.0) + 0.15 * pnNoise1(x * 5.1 + 9.0));
    float y = bearing * 4.3 + 40.0;
    float near = 0.008 + 0.05 * (0.6 * pnNoise1(y) + 0.4 * pnNoise1(y * 2.7 + 2.0))
        * (0.4 + 0.6 * smoothstep(0.1, 0.9, abs(bearing)));
    return float2(far, near);
}

// Everything above the horizon along d: sky, stars, curtains, and mountains. grain is how much sky one pixel
// covers.
float3 pnSky(float3 d, float grain)
{
    float rise = d.y / max(length(d.xz), 1e-4);
    float bearing = atan2(d.x, d.z);

    float3 curtains = 0.0;
    if (d.y > 0.02)
        curtains = pnCurtainLight(d) * smoothstep(0.02, 0.07, d.y);

    // The glow the lights lay over the whole scene.
    float lit = 0.3 + 0.7 * (PnHeard.x + PnHeard.y + PnHeard.z) / 3.0;
    float3 cast = PnBody * lit;

    // Night sky, a little paler toward the horizon, with a far arc of light low down.
    float3 sky = lerp(float3(0.012, 0.03, 0.06), float3(0.004, 0.007, 0.022), saturate(rise * 1.3));
    float arc = exp(-rise * 7.0) * (0.75 + 0.25 * sin(bearing * 5.0 + Time * 0.2));
    sky += cast * arc * (0.05 + 0.05 * Intensity);

    // Stars, each a couple of pixels across, fading behind the lights: one to a cell of a grid laid over the sky.
    float3 chart = d * 70.0;
    float3 cell = floor(chart);
    float pick = hash(cell.xy + 0.37 * cell.z + 1.3);
    float3 spot = cell + 0.25 + 0.5 * float3(hash(cell.xz + 3.1), hash(cell.yz + 8.7), hash(cell.xy + 5.9 * cell.z));
    float size = max(grain * 70.0 * 0.8, 0.02);
    float star = smoothstep(size, 0.0, length(chart - spot)) * step(0.83, pick);
    float shine = hash(cell.yx + 2.0 * cell.z + 5.5);
    star *= shine * shine * (0.75 + 0.25 * sin(Time * (0.8 + 2.0 * pick) + 40.0 * shine));
    float behind = saturate(1.0 - 0.9 * dot(curtains, float3(0.3, 0.5, 0.2)));
    sky += float3(0.8, 0.9, 1.1) * star * 1.1 * behind * smoothstep(0.0, 0.1, rise);

    float3 colour = sky + curtains;

    // Mountains: a far snowy range catching the lights, and dark near hills.
    if (rise < 0.2)
    {
        float2 ridge = pnRidge(bearing);
        float edge = max(grain, 0.002);
        float snow = 0.35 + 0.65 * noise(float2(bearing * 26.0, rise * 60.0));
        float3 range = float3(0.01, 0.018, 0.035) + cast * (0.012 + 0.05 * snow * saturate(rise / ridge.x));
        colour = lerp(colour, range, smoothstep(edge, -edge, rise - ridge.x));
        float3 hills = float3(0.004, 0.007, 0.014) + cast * 0.004;
        colour = lerp(colour, hills, smoothstep(edge, -edge, rise - ridge.y));
    }
    return colour;
}

// How near ground point q is to a crack in the ice: 0 on a crack, rising away from it.
float pnCrack(float2 q)
{
    float2 cell = floor(q);
    float2 f = q - cell;
    float first = 8.0, second = 8.0;
    [unroll]
    for (int j = -1; j <= 1; j++)
    {
        [unroll]
        for (int i = -1; i <= 1; i++)
        {
            float2 o = float2(i, j);
            float2 at = o + float2(hash(cell + o), hash(cell + o + 17.3)) - f;
            float dd = dot(at, at);
            if (dd < first)
            {
                second = first;
                first = dd;
            }
            else
                second = min(second, dd);
        }
    }
    return sqrt(second) - sqrt(first);
}

float3 Render(float2 uv, float2 p)
{
    // The music.
    PnSound = (pnPart(0.1) + pnPart(0.3) + pnPart(0.5) + pnPart(0.7)) / 4.0;
    PnHeard = float3(pnLoud(0.12), pnLoud(0.42), pnLoud(0.72));
    PnSince = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    PnFollow = saturate(SongMapped * 2.0);

    // At the drop the gathered hem lets go over a third of a second, and the rays tower and slowly settle.
    float sinceDrop = -log(max(DropPulse, 0.002)) / 1.5;
    float dropped = DropPulse > 0.003 ? 1.0 : 0.0;
    float letGo = dropped * (1.0 - smoothstep(0.0, 0.35, sinceDrop));
    PnGather = max(smoothstep(0.0, 1.0, BuildUp), letGo);
    PnBurst = dropped * smoothstep(0.0, 0.45, sinceDrop) * exp(-0.6 * sinceDrop) * smoothstep(3.8, 2.8, sinceDrop);
    PnReach = (0.65 + 0.9 * Intensity) * (1.0 - 0.5 * PnGather) + 0.85 * PnBurst;

    // The colours turn every eight beats, over about a beat.
    float turn = BeatGlide / 8.0;
    float3 body0, fringe0, crown0, body1, fringe1, crown1;
    pnSet(floor(turn), body0, fringe0, crown0);
    pnSet(floor(turn) + 1.0, body1, fringe1, crown1);
    float mix = smoothstep(0.86, 1.0, frac(turn));
    PnBody = lerp(body0, body1, mix);
    PnFringe = lerp(fringe0, fringe1, mix);
    PnCrown = lerp(crown0, crown1, mix);

    // A still camera on the shore, head tipped back.
    float sp, cp;
    sincos(PnPitch, sp, cp);
    float up = -p.y;
    float3 d = normalize(float3(p.x, up * cp + sp, cp - up * sp));
    float pixel = pixelSize();

    // Below the horizon, the frozen lake: black ice that holds the sky in a dim mirror, gently warped where the
    // ice is uneven, with pale cracks running through it. Its detail fades into its mean far off, where it
    // would crawl.
    bool ice = d.y < 0.0;
    float2 on = d.xz * (0.1 / max(-d.y, 1e-3));
    float footprint = pixel * 0.1 / max(d.y * d.y, 1e-4);
    float near = saturate(1.5 - 6.0 * footprint);
    float3 look = d;
    if (ice)
    {
        float uneven = (noise(on * float2(1.3, 4.0) + 7.0) - 0.5) * saturate(1.5 - 0.6 * footprint);
        look = normalize(float3(d.x, -d.y * (1.0 + 0.15 * uneven) + 0.002, d.z));
    }

    float3 colour = pnSky(look, ice ? pixel * 1.3 : pixel);
    if (!ice)
        return colour;

    float crack = pnCrack(on * 3.0);
    float width = 0.04 + 3.0 * footprint;
    float vein = smoothstep(width, 0.0, crack) * near;
    float frost = noise(on * 6.0) * near;
    float glance = 0.4 + 0.4 * pow(1.0 - saturate(-d.y), 4.0);
    colour *= glance * (1.0 - 0.6 * vein);
    colour += float3(0.006, 0.01, 0.016) * (1.0 + frost) + (PnBody * 0.02 + 0.015) * vein;
    return colour;
}
