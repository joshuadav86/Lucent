// Name: Hopper Crystals
// A cluster of bismuth crystals turning in the dark. Each is a cube of rainbow-tarnished metal whose faces have been
// left behind as square staircases going down into pits, the way real bismuth grows, and fresh stairs keep opening in
// every pit and climbing to the rim. The crystals work like loudspeakers: on each beat the pits plunge and spring
// back, bottom first, and the crystals step out of the cluster by turns; the stairs wind to and fro in time. Each
// crystal listens to its own part of the music and lights its stairs from the pit outwards, as far up as that part is
// loud, and a square of colour runs up every staircase on the beat. A build-up draws the cluster tight and fills every
// pit with light, and the drop throws it open.
// Family: Ray traced
// Tags: 3D, Geometric, Colourful, Intense
// Added: 2026-12-23 12:10

static const int HcCrystals = 12;
static const int HcStairs = 12;         // stairs in each pit
static const float HcZoom = 2.15;

// The crystals: which way each stands from the middle and how far; its own x and y axes; and its half size, with
// the part of the music it listens to.
static const float4 HcWay[HcCrystals] =
{
    float4(0.0000, 0.0000, 0.0000, 0.000),
    float4(0.9238, 0.0155, 0.3825, 1.231),
    float4(-0.9409, -0.0305, 0.3373, 1.292),
    float4(0.1445, 0.9879, 0.0571, 1.084),
    float4(-0.2604, -0.9621, -0.0815, 1.171),
    float4(-0.3924, 0.0144, 0.9197, 1.204),
    float4(0.1768, -0.0804, -0.9810, 1.111),
    float4(0.6417, -0.7664, 0.0308, 1.209),
    float4(-0.6963, 0.6583, -0.2860, 1.209),
    float4(0.8665, 0.3314, -0.3733, 1.173),
    float4(-0.6754, -0.0725, -0.7338, 1.208),
    float4(0.3148, 0.0193, 0.9490, 0.947)
};
static const float3 HcSide[HcCrystals] =
{
    float3(1.0000, 0.0000, 0.0000),
    float3(0.9945, 0.0225, -0.1023),
    float3(0.9239, -0.0088, 0.3826),
    float3(0.9764, -0.1401, -0.1643),
    float3(0.9855, -0.1605, -0.0547),
    float3(0.9010, -0.1124, 0.4190),
    float3(0.9953, 0.0972, 0.0001),
    float3(0.8615, 0.4677, -0.1978),
    float3(0.9459, -0.3240, -0.0161),
    float3(0.9425, 0.3038, 0.1391),
    float3(0.9795, 0.0402, -0.1973),
    float3(0.9997, 0.0155, 0.0183)
};
static const float3 HcUp[HcCrystals] =
{
    float3(0.0000, 1.0000, 0.0000),
    float3(-0.0161, 0.9979, 0.0633),
    float3(0.0646, 0.9890, -0.1333),
    float3(0.1575, 0.9826, 0.0980),
    float3(0.1686, 0.9619, 0.2151),
    float3(-0.0043, 0.9635, 0.2678),
    float3(-0.0962, 0.9848, 0.1444),
    float3(-0.3538, 0.8322, 0.4270),
    float3(0.3133, 0.8994, 0.3049),
    float3(-0.2922, 0.9514, -0.0974),
    float3(-0.0298, 0.9980, 0.0554),
    float3(-0.0238, 0.7432, 0.6686)
};
static const float4 HcHalf[HcCrystals] =
{
    float4(0.54, 0.50, 0.52, 0.12),
    float4(0.50, 0.46, 0.47, 0.10),
    float4(0.46, 0.52, 0.44, 0.30),
    float4(0.44, 0.42, 0.48, 0.18),
    float4(0.50, 0.44, 0.42, 0.24),
    float4(0.36, 0.34, 0.38, 0.42),
    float4(0.50, 0.48, 0.46, 0.36),
    float4(0.30, 0.33, 0.31, 0.54),
    float4(0.33, 0.30, 0.36, 0.48),
    float4(0.32, 0.34, 0.30, 0.62),
    float4(0.38, 0.34, 0.35, 0.68),
    float4(0.23, 0.22, 0.24, 0.76)
};

static float HcSound;                   // how loud the music is just now, across all its parts
static float HcSince;                   // 0..1 through the current beat, for the running square of light
static float HcPush;                    // 0..1, swelling and settling on each beat, for the shapes
static float HcGather;                  // 0..1 through a build-up
static float HcBurst;                   // rises and fades after a drop
static float HcTurn;                    // turns the colours, a little every eight beats

// What a ray found.
struct HcHit
{
    float t;
    int crystal;                        // -1 for nothing
    int axis;                           // the face it went in by: 0, 1, 2 for x, y, z
    float side;                         // and which of the two
    int stair;                          // the stair it stopped at, -1 on the rim
    float3 normal;                      // in the crystal's own axes
    float deep;                         // 0 at the rim, 1 at the bottom of the pit
    float lip;                          // how far from the edge of the stair, in the cluster's units
    float nook;                         // how far from the foot of the stair above
};

// One part of the music, with the high notes made up to stand level with the low ones.
float hcPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is, partly against the music as a whole, from a broad part of it, answered gently.
// It leans on the whole only so far, or every kick would drown the other parts and dim their crystals.
float hcLoud(float x)
{
    float heard = (hcPart(max(x - 0.07, 0.07)) + hcPart(x) + hcPart(x + 0.07)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.12 - 0.35 * HcSound) / (0.3 + 0.4 * HcSound)));
}

// Where crystal i stands. They step out of the cluster by turns, odd ones on one beat and even ones on the next.
float3 hcPlace(int i)
{
    float mine = 0.5 + 0.5 * cos(PI * (BeatGlide + i));
    float drift = 0.012 + 0.012 * sin(Time * 0.7 + i * 2.4);
    float away = HcWay[i].w + drift + 0.2 * mine * (0.3 + 0.7 * Intensity) * (1.0 - 0.8 * HcGather) + 0.42 * HcBurst;
    return HcWay[i].xyz * (i == 0 ? 0.0 : away);
}

// The opening at the top of stair k of a pit: its low and high sides across the face. The stairs climb steadily
// to the rim, where they vanish into it, as new ones open at the bottom.
float hcAlong(int k, float flow)
{
    return (k + 1.0 - frac(flow)) / HcStairs;
}

float4 hcOpening(int k, float flow, float2 wide, float seed)
{
    float x = hcAlong(k, flow);
    float id = k + floor(flow);
    // No side grows quite like another.
    float4 uneven = 0.5 * sin(id * float4(2.1, 3.7, 5.3, 1.9) + seed * float4(11.0, 17.0, 23.0, 31.0));
    uneven *= min(x, 1.0 - x) * 0.6 * (wide.x + wide.y) / HcStairs * 2.0;
    float2 middle = x * wide * 0.22 * float2(sin(seed * 40.0), cos(seed * 53.0));
    return float4(middle - wide * (1.0 - x) + uneven.xy, middle + wide * (1.0 - x) + uneven.zw);
}

// How far the bottom of a pit is wound round against its rim: the stairs twist to and fro like a spring, once every four beats.
// (The eased beat count never jumps, even when a beat followed by ear is lost or found again.)
float hcWind(float seed)
{
    float swing = sin(2.0 * PI * (BeatGlide * 0.25 + seed)) * (0.22 + 0.2 * Intensity);
    return swing + 0.12 * sin(Time * 0.6 + seed * 20.0) + 0.7 * HcBurst * (seed < 0.5 ? -1.0 : 1.0);
}

// How deep the tread under stair k lies. The whole pit works like a loudspeaker's cone.
float hcDepth(int k, float flow, float tall, float seed)
{
    float x = hcAlong(k, flow);
    float push = HcPush * (0.5 + 0.5 * x) * (0.6 + 0.4 * Intensity);
    float steep = 0.42 + 0.06 * sin(Time * 0.5 + seed * 30.0) + 0.45 * push - 0.22 * HcGather + 0.3 * HcBurst;
    return tall * x * clamp(steep, 0.12, 0.92);
}

// Follow a ray through a pit from stair k: q is where it is across the face and z how deep, moving at dq and dz.
// Gives false if it comes back out.
bool hcPit(float2 q, float2 dq, float z, float dz, int k, float2 wide, float tall, float flow, float seed, inout HcHit hit)
{
    // One way out: Direct3D's compiler loses track of what is set when a loop returns from its middle.
    bool stopped = false;
    float wind = hcWind(seed);
    float4 open = hcOpening(k, flow, wide, seed);
    float turn = wind * hcAlong(k, flow);
    float roof = k > 0 ? hcDepth(k - 1, flow, tall, seed) : 0.0;
    float bed = max(hcDepth(k, flow, tall, seed), roof);
    [loop]
    for (int n = 0; n < HcStairs; n++)
    {
        // Each stair is square to itself, turned a little from the one above.
        float2 at = rotate(q, -turn);
        float2 way = rotate(dq, -turn);
        way = float2(abs(way.x) < 1e-6 ? 1e-6 : way.x, abs(way.y) < 1e-6 ? 1e-6 : way.y);
        float2 reach = (float2(way.x > 0.0 ? open.z : open.x, way.y > 0.0 ? open.w : open.y) - at) / way;
        float wall = max(min(reach.x, reach.y), 0.0);
        float level = dz > 0.0 ? (bed - z) / dz : (dz < 0.0 ? (roof - z) / dz : 1e5);
        if (wall < level)
        {
            // Stopped by the riser.
            float2 back = reach.x < reach.y ? float2(way.x > 0.0 ? -1.0 : 1.0, 0.0) : float2(0.0, way.y > 0.0 ? -1.0 : 1.0);
            hit.t = wall;
            hit.stair = k;
            hit.normal = float3(rotate(back, turn), 0.0);
            hit.deep = hcAlong(k, flow);
            hit.lip = z + dz * wall - roof;
            hit.nook = bed - (z + dz * wall);
            stopped = true;
            break;
        }

        if (dz > 0.0)
        {
            int under = min(k + 1, HcStairs - 1);
            float2 on = q + dq * level;
            float4 next = hcOpening(under, flow, wide, seed);
            float nextTurn = wind * hcAlong(under, flow);
            float2 there = rotate(on, -nextTurn);
            float inside = min(min(there.x - next.x, next.z - there.x), min(there.y - next.y, next.w - there.y));
            if (k == HcStairs - 1 || inside < 0.0)
            {
                // Landed on the tread.
                at += way * level;
                hit.t = level;
                hit.stair = k;
                hit.normal = float3(0.0, 0.0, 1.0);
                hit.deep = hcAlong(k, flow);
                hit.lip = k == HcStairs - 1 ? 1.0 : -inside;
                hit.nook = min(min(at.x - open.x, open.z - at.x), min(at.y - open.y, open.w - at.y));
                stopped = true;
                break;
            }
            k++;
            open = next;
            turn = nextTurn;
            roof = bed;
            bed = max(hcDepth(k, flow, tall, seed), roof);
        }
        else
        {
            if (k == 0)
                break;
            k--;
            open = hcOpening(k, flow, wide, seed);
            turn = wind * hcAlong(k, flow);
            bed = roof;
            roof = k > 0 ? hcDepth(k - 1, flow, tall, seed) : 0.0;
        }
    }
    return stopped;
}

// The three numbers of v put in the order (across, up, out) for a face on `axis`, and back.
float3 hcToFace(float3 v, int axis)
{
    return axis == 0 ? v.yzx : (axis == 1 ? v.zxy : v.xyz);
}

float3 hcFromFace(float3 v, int axis)
{
    return axis == 0 ? v.zxy : (axis == 1 ? v.yzx : v.xyz);
}

float3 hcInto(float3 v, int i)
{
    return float3(dot(v, HcSide[i]), dot(v, HcUp[i]), dot(v, cross(HcSide[i], HcUp[i])));
}

float3 hcOutOf(float3 v, int i)
{
    return HcSide[i] * v.x + HcUp[i] * v.y + cross(HcSide[i], HcUp[i]) * v.z;
}

float hcSeed(int i, int axis, float side)
{
    return frac(i * 0.377 + axis * 0.213 + side * 0.091 + 0.13);
}

float hcFlow(float seed)
{
    return Time * (0.3 + 0.2 * seed) + BeatGlide * 0.025 + seed * 20.0;
}

// How wide the flat rim round each pit is.
static const float HcRim = 0.05;


// Go in by a face of crystal i at o (in the crystal's own axes), or on from stair k of its pit.
bool hcFace(int i, float3 o, float3 d, int axis, float side, int k, inout HcHit hit)
{
    float3 h = hcToFace(HcHalf[i].xyz, axis);
    float3 fo = hcToFace(o, axis);
    float3 fd = hcToFace(d, axis);
    fo.z *= side;
    fd.z *= side;
    float seed = hcSeed(i, axis, side);
    float flow = hcFlow(seed);
    float2 wide = h.xy - HcRim;
    hit.crystal = i;
    hit.axis = axis;
    hit.side = side;
    bool found = false;
    if (k < 0)
    {
        k = 0;
        float4 open = hcOpening(0, flow, wide, seed);
        float2 at = rotate(fo.xy, -hcWind(seed) * hcAlong(0, flow));
        float inside = min(min(at.x - open.x, open.z - at.x), min(at.y - open.y, open.w - at.y));
        if (inside < 0.0)
        {
            hit.t = 0.0;
            hit.stair = -1;
            hit.normal = float3(0.0, 0.0, 1.0);
            hit.deep = 0.0;
            hit.lip = min(-inside, min(h.x - abs(fo.x), h.y - abs(fo.y)));
            hit.nook = 1.0;
            found = true;
        }
    }
    if (!found)
        found = hcPit(fo.xy, fd.xy, h.z - fo.z, -fd.z, k, wide, h.z, flow, seed, hit);
    if (found)
        hit.normal = hcFromFace(float3(hit.normal.xy, hit.normal.z * side), axis);
    return found;
}

// The lips of a crystal: bars that grow along its edges from three of its corners, ahead of its faces, as bismuth's
// edges do. They reach further along on the beat.
void hcLips(int i, float3 lo, float3 ld, inout HcHit best)
{
    float3 h = HcHalf[i].xyz;
    [loop]
    for (int n = 0; n < 4; n++)
    {
        float4 pick = frac(float4(0.754, 0.569, 0.618, 0.414) * (i * 4.0 + n + 1.0));
        int axis = (int)((uint)(n + i) % 3u);
        float3 corner = float3(pick.x < 0.5 ? -1.0 : 1.0, pick.y < 0.5 ? -1.0 : 1.0, pick.z < 0.5 ? -1.0 : 1.0);
        float3 along = float3(axis == 0 ? 1.0 : 0.0, axis == 1 ? 1.0 : 0.0, axis == 2 ? 1.0 : 0.0);
        float length2 = dot(h, along) * (0.3 + 0.35 * pick.w + 0.25 * HcPush);
        float3 size = lerp(float3(1.0, 1.0, 1.0) * 0.5 * HcRim, length2, along) + 0.012;
        float3 middle = corner * (h + 0.012 + 0.006 * n - size);
        float3 slope = 1.0 / ld;
        float3 a = (middle - lo) * slope;
        float3 b = size * abs(slope);
        float3 enter = a - b;
        float3 leave = a + b;
        float t = max(max(enter.x, enter.y), enter.z);
        if (t < 0.0 || t > best.t || t > min(min(leave.x, leave.y), leave.z))
            continue;
        best.t = t;
        best.crystal = i;
        best.axis = enter.x >= enter.y && enter.x >= enter.z ? 0 : (enter.y >= enter.z ? 1 : 2);
        best.normal = -sign(ld) * float3(best.axis == 0 ? 1.0 : 0.0, best.axis == 1 ? 1.0 : 0.0, best.axis == 2 ? 1.0 : 0.0);
        best.side = dot(best.normal, 1.0);
        best.stair = -1;
        best.deep = 0.0;
        best.nook = 1.0;
        float3 inside = size - abs(lo + ld * t - middle) + 10.0 * abs(best.normal);
        best.lip = min(min(inside.x, inside.y), inside.z);
    }
}

// Where a ray enters crystal i's cube: x the distance, or -1 if it misses, and which axis it crossed in y.
float2 hcCube(int i, float3 lo, float3 ld)
{
    float3 slope = 1.0 / ld;
    float3 a = -lo * slope;
    float3 b = HcHalf[i].xyz * abs(slope);
    float3 enter = a - b;
    float3 leave = a + b;
    float t = max(max(enter.x, enter.y), enter.z);
    bool missed = t < 0.0 || t > min(min(leave.x, leave.y), leave.z);
    return float2(missed ? -1.0 : t, enter.x >= enter.y && enter.x >= enter.z ? 0.0 : (enter.y >= enter.z ? 1.0 : 2.0));
}

// Whether a ray passes near enough to crystal i to meet it.
bool hcNear(int i, float3 at, float3 d)
{
    float3 h = HcHalf[i].xyz + 0.03;
    float along = dot(at, d);
    return dot(at, at) - along * along < dot(h, h);
}

// A direction in crystal i's own axes, never quite level with a face.
float3 hcAim(float3 d, int i)
{
    float3 ld = hcInto(d, i);
    return float3(abs(ld.x) < 1e-5 ? 1e-5 : ld.x, abs(ld.y) < 1e-5 ? 1e-5 : ld.y, abs(ld.z) < 1e-5 ? 1e-5 : ld.z);
}

// The first thing a ray meets, leaving out crystal `skip`. The crystals stand clear of each other and every pit has
// a bottom, so the first cube a ray enters is the one it ends in, and only that one's stairs need following.
HcHit hcTrace(float3 o, float3 d, int skip)
{
    HcHit best = (HcHit)0;
    best.t = 1e3;
    best.crystal = -1;
    int pit = -1;
    [loop]
    for (int i = 0; i < HcCrystals; i++)
    {
        float3 at = o - hcPlace(i);
        if (i == skip || !hcNear(i, at, d))
            continue;

        float3 lo = hcInto(at, i);
        float3 ld = hcAim(d, i);
        float before = best.t;
        hcLips(i, lo, ld, best);
        if (best.t < before)
            pit = -1;
        float2 cube = hcCube(i, lo, ld);
        if (cube.x >= 0.0 && cube.x < best.t)
        {
            best.t = cube.x;
            best.crystal = i;
            best.axis = (int)(cube.y + 0.5);
            pit = i;
        }
    }

    if (pit >= 0)
    {
        float3 ld = hcAim(d, pit);
        float enter = best.t;
        float side = dot(ld, float3(best.axis == 0 ? 1.0 : 0.0, best.axis == 1 ? 1.0 : 0.0, best.axis == 2 ? 1.0 : 0.0)) < 0.0 ? 1.0 : -1.0;
        hcFace(pit, hcInto(o - hcPlace(pit), pit) + ld * enter, ld, best.axis, side, -1, best);
        best.t += enter;
    }
    return best;
}

// Whether another crystal than `skip` stands between o and a lamp `most` away along d.
bool hcShaded(float3 o, float3 d, int skip, float most)
{
    bool hidden = false;
    [loop]
    for (int i = 0; i < HcCrystals; i++)
    {
        float3 at = o - hcPlace(i);
        if (i == skip || !hcNear(i, at, d))
            continue;
        float t = hcCube(i, hcInto(at, i), hcAim(d, i)).x;
        if (t >= 0.0 && t < most)
        {
            hidden = true;
            break;
        }
    }
    return hidden;
}

// The colours of bismuth's oxide skin: light bouncing off its top and its bottom adds up for some colours and
// cancels for others. `path` is how much further the light off the bottom goes, in nanometres; gold, rose, violet,
// blue, teal, and green come in turn as it grows.
float3 hcSkin(float path)
{
    float3 film = 0.5 - 0.5 * cos(2.0 * PI * path / float3(625.0, 535.0, 455.0));
    return film * 0.92 + 0.05;
}

// The dark studio round the cluster: two great soft lamps, one teal and one violet, and a narrow warm one.
float3 hcStudio(float3 d)
{
    float3 glow2 = lerp(float3(0.035, 0.03, 0.07), float3(0.03, 0.08, 0.11), 0.5 + 0.5 * d.x);
    glow2 += float3(0.55, 1.0, 1.15) * smoothstep(0.55, 0.95, dot(d, normalize(float3(0.7, 0.75, -0.5))));
    glow2 += float3(1.0, 0.5, 1.15) * smoothstep(0.6, 0.98, dot(d, normalize(float3(-0.9, 0.1, -0.35))));
    glow2 += float3(1.5, 1.15, 0.7) * smoothstep(0.86, 0.97, dot(d, normalize(float3(-0.25, 0.95, -0.1))));
    return glow2;
}

// Flakes of the metal hanging in the dark behind the cluster, tumbling and winking; the high notes light them.
float3 hcFlakes(float2 p, float spin)
{
    float3 sum = 0.0;
    float heard = hcLoud(0.74);
    [loop]
    for (int layer = 0; layer < 2; layer++)
    {
        float scale = 3.2 + 2.3 * layer;
        float2 q = p * scale * (1.0 - 0.12 * HcBurst) + float2(spin * 5.0 / (1.0 + layer), Time * 0.05) + layer * 17.3;
        float2 cell = floor(q);
        float2 key = wrap(cell, 256.0);
        float pick = hash(key + 3.1 * layer);
        float turn = Time * (0.4 + pick) + pick * 40.0;
        float2 at = rotate(q - cell - 0.5 - 0.3 * float2(sin(pick * 91.0), cos(pick * 57.0)), turn * 0.6);
        at.y /= max(abs(cos(turn)), 0.12);
        float size = 0.035 + 0.03 * frac(pick * 7.0);
        float soft = 1.5 * pixelSize() * scale;
        float flake = smoothstep(soft, -soft, max(abs(at.x), abs(at.y)) - size) * step(0.55, pick);
        float wink = pow(0.5 + 0.5 * cos(turn * 2.0), 6.0);
        sum += hcSkin(380.0 + 600.0 * frac(pick * 13.0)) * flake * (0.12 + 0.5 * wink) * (0.5 + 1.2 * heard) / (1.0 + layer);
    }
    return sum;
}

float3 Render(float2 uv, float2 p)
{
    // The music.
    HcSound = (hcPart(0.1) + hcPart(0.3) + hcPart(0.5) + hcPart(0.7)) / 4.0;
    HcSince = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);
    HcPush = smoothstep(0.3, 0.95, BeatSwell);

    // A drop heard live comes at half strength; count from its own full strength. Only a mapped song's build-up is
    // sure to end in one, so only there is the gathering held on to and let go.
    bool mapped = SongMapped > 0.75;
    float pulse = DropPulse * (mapped ? 1.0 : 2.0);
    float sinceDrop = -log(clamp(pulse, 0.002, 1.0)) / 1.5;
    float dropped = pulse > 0.003 ? 1.0 : 0.0;
    float letGo = mapped ? dropped * (1.0 - smoothstep(0.0, 0.3, sinceDrop)) : 0.0;
    HcGather = max(smoothstep(0.0, 1.0, BuildUp), letGo);
    HcBurst = dropped * smoothstep(0.0, 0.4, sinceDrop) * exp(-0.8 * sinceDrop) * smoothstep(3.8, 2.6, sinceDrop);
    HcTurn = floor(BeatGlide / 8.0) + smoothstep(0.86, 1.0, frac(BeatGlide / 8.0));

    // The camera goes slowly round the cluster; the lamps stay with the camera, so the glints travel.
    float spin = Time * 0.17;
    float tip = 0.38 + 0.3 * sin(Time * 0.083);
    float3 ahead = float3(sin(spin) * cos(tip), -sin(tip), cos(spin) * cos(tip));
    float3 right = float3(cos(spin), 0.0, -sin(spin));
    float3 up = cross(ahead, right);
    float3 o = -ahead * 6.2;
    float3 d = normalize(ahead * HcZoom * 1.55 + right * p.x - up * p.y);
    float pixel = pixelSize() / (HcZoom * 1.55) * 6.0;

    float3 lampAt = right * 1.9 + up * 2.3 - ahead * 2.6;
    float3 colour = 0.0;
    float3 carry = 1.0;
    float beatLight = HcPush;

    HcHit hit = (HcHit)0;
    hit.crystal = -1;
    hit.stair = -1;
    int from = -1;                       // the crystal the ray last bounced off
    int bounces = Quality < 0.5 ? 1 : 2;
    [loop]
    for (int bounce = 0; bounce < bounces; bounce++)
    {
        // First on through the pit the ray bounced inside of, if it did, and then out among the others.
        bool own = false;
        if (hit.stair >= 0)
        {
            HcHit inside = hit;
            own = hcFace(from, hcInto(o - hcPlace(from), from), hcInto(d, from), hit.axis, hit.side, hit.stair, inside);
            hit = inside;
        }
        if (!own)
            hit = hcTrace(o, d, from);

        float3 seen = float3(dot(d, right), dot(d, up), dot(d, ahead));
        if (hit.crystal < 0)
        {
            if (bounce > 0)
                colour += carry * hcStudio(seen);
            break;
        }

        int i = hit.crystal;
        float3 at = o + d * hit.t;
        float3 local = hcInto(at - hcPlace(i), i);
        float3 normal = hcOutOf(hit.normal, i);
        float slant = saturate(-dot(d, normal));
        float seed = hcSeed(i, hit.axis, hit.side);
        float id = hit.stair + floor(hcFlow(seed));

        // The stairs lit from the bottom of the pit, as far up as this crystal's part of the music is loud.
        float loud = max(0.12 + 0.88 * hcLoud(HcHalf[i].w), HcGather);
        float up2 = 1.0 - hit.deep;
        float sunk = saturate(hit.deep * HcStairs);     // falls to 0 as a stair melts into the rim, so nothing jumps there
        float lit = smoothstep(-0.22, 0.22, loud * 1.3 - 0.15 - up2) * lerp(0.6, 1.0, sunk);
        // The square of colour running up the stairs on the beat.
        float ran = up2 - 1.25 * HcSince;
        float ring = exp(-ran * ran * 45.0) * smoothstep(0.0, 0.08, HcSince) * (1.0 - HcSince);

        // The skin's thickness changes from the rim to the pit, a little from stair to stair, and with the music.
        float cloud = noise(local.xy * 2.2 + local.z * 1.7 + i * 7.0);
        float path = 370.0 + 330.0 * (0.5 + 0.5 * cos(2.0 * PI * (i * 0.309 + 0.155 * HcTurn))) + 380.0 * hit.deep + 35.0 * sunk * sin(id * 2.4)
                   + 150.0 * dot(local, float3(0.5, 0.7, -0.6)) + 90.0 * cloud + 80.0 * sin(Time * 0.21 + i)
                   + 170.0 * ring + 130.0 * loud;
        float3 skin = hcSkin(path * (0.8 + 0.2 * slant));

        // Corners of the stairs gather shade and their edges catch the light.
        float shade = lerp(1.0, lerp(0.35, 1.0, smoothstep(0.0, 0.05, hit.nook)), sunk) * (1.0 - 0.45 * hit.deep);
        float grain = pixel / max(slant, 0.2);
        float edge = smoothstep(max(0.007, 1.3 * grain), 0.0, hit.lip) * saturate(0.012 / max(grain, 0.004));

        // The lamp is near, so its sheen slides across the flat faces.
        float3 toLamp = normalize(lampAt - at);
        float facing = saturate(dot(normal, toLamp));
        float sheen = pow(saturate(dot(normal, normalize(toLamp - d))), 22.0);
        if (bounce == 0 && facing > 0.0)
        {
            // Is the lamp hidden by the pit's own walls, or by another crystal?
            float3 above = at + normal * 0.002;
            bool hidden = false;
            if (hit.stair >= 0)
            {
                HcHit block = (HcHit)0;
                hidden = hcFace(i, hcInto(above - hcPlace(i), i), hcInto(toLamp, i), hit.axis, hit.side, hit.stair, block);
            }
            if (!hidden)
                hidden = hcShaded(above, toLamp, i, length(lampAt - at));
            facing *= hidden ? 0.15 : 1.0;
            sheen *= hidden ? 0.0 : 1.0;
        }

        // Treads catch more of their own light than risers, so a lit pit keeps its shape.
        bool riser = hit.stair >= 0 && abs(dot(hit.normal, hcFromFace(float3(0.0, 0.0, 1.0), hit.axis))) < 0.5;
        float shape = shade * (riser ? 0.35 : 1.0);
        float3 here = skin * shade * (0.06 + 0.85 * facing) + lerp(skin, 1.0, 0.5) * sheen * shade * 0.8;
        here += skin * shape * (0.06 + 0.75 * lit + 1.6 * ring + 0.4 * HcBurst);
        here += lerp(skin, 1.0, 0.35) * edge * (0.25 + 0.5 * lit + 0.6 * ring);
        colour += carry * here * (bounce == 0 ? 1.0 : 0.8);

        if (bounce == bounces - 1)
            break;

        // Polished metal: go on with the reflection, out of this pit if it is in one.
        float rim = pow(1.0 - slant, 5.0);
        carry *= lerp(skin, 1.0, rim) * 0.75 * lerp(0.5, 1.0, shade);
        d = reflect(d, normal);
        o = at + normal * 0.002;
        from = i;
    }

    // Behind the cluster, a soft glow of teal and violet that swells with the beat.
    if (all(carry == 1.0) && hit.crystal < 0)
    {
        float2 lean = rotate(p, Time * 0.07);
        float away = length(p * float2(0.75, 1.0));
        float3 hue = lerp(float3(0.26, 0.08, 0.42), float3(0.05, 0.26, 0.4), 0.5 + 0.5 * sin(lean.x * 1.2));
        colour = hue * exp(-away * away * 1.1) * (0.35 + 0.25 * hcLoud(0.1) + 0.3 * beatLight * Intensity + 0.7 * HcBurst) + float3(0.006, 0.007, 0.014);
        colour += hcFlakes(p, spin);
    }

    return colour;
}
