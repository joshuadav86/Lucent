// Name: Arcology
// A slow flight down a canyon of colossal stepped towers at sunrise, deep in a rose and violet haze, with the sun
// low ahead pouring shafts of gold between them. Thousands of windows glint on the towers' dark faces, red beacons
// crown them, and gold signs hang on their sides. The city grooves with the music: a wave rolls across the skyline
// once a bar, lifting and settling the towers' crowns; on every beat a band of light climbs each tower from its foot
// to its crown; the sun's shafts swing to and fro across the haze in time; the beacons blink on the beat; and the
// windows of the low floors answer the bass while those higher up answer the treble.
// Family: Fly-through
// Tags: 3D, Colourful, Calm
// Added: 2026-12-09 09:08

static const float ArCell = 8.0;        // the city's blocks, one tower to a block
static const float ArEyeHigh = 38.0;    // how high the flight goes
static float ArSound;                    // how loud the music is just now, taken across all its parts
static float ArSince;                    // 0..1 through the current beat, for the climbing band of light

// One part of the music, with the high notes made up to stand level with the low ones.
float arPart(float x)
{
    return spectrum(x) * (1.0 + 0.9 * x);
}

// How loud one part of the music is against the music as a whole, from a broad part of it, answered gently.
float arLoud(float x)
{
    float heard = (arPart(x - 0.035) + arPart(x) + arPart(x + 0.035)) / 3.0;
    return smoothstep(0.0, 1.0, saturate((heard - 0.55 * ArSound) / (0.9 * ArSound + 0.15)));
}

// The tower on block `id`: x its half width, y the height of its crown, z how far its centre sits off the block's
// centre (along x), w a number of its own. A block with no tower has height 0. The city repeats every 512 blocks
// along the flight, so the distance flown can wrap without a seam.
float4 arTower(float2 id)
{
    float2 key = float2(id.x, wrap(id.y, 512.0));
    float own = hash(key * 1.37 + 0.5);
    float tall = hash(key * 0.71 + 3.1);
    float w = 1.7 + 1.6 * hash(key + 7.7);
    float off = (hash(key + 11.3) - 0.5) * (3.6 - w) * 1.6;
    float h = 22.0 + 70.0 * tall * tall;

    // Along the line of flight the towers stay well below the camera.
    float lane = abs(id.x + 0.5) * ArCell;
    if (lane < 14.0)
        h = 8.0 + 14.0 * tall;
    if (own < 0.12)
        h = 0.0;

    // The skyline's groove: a wave crossing the city once a bar lifts and settles each crown in turn, deeper in
    // the more intense parts of a song, with a slow sway of its own beneath it for music with no beat.
    float swing = sin(2.0 * PI * (BarPhase - 0.045 * id.x - 0.03 * key.y));
    float drift = sin(Time * 0.6 + own * 6.2832);
    h += h > 0.0 ? (0.5 + 1.1 * Intensity) * swing * (h / 60.0) + 0.8 * drift : 0.0;
    return float4(w, h, off, own);
}

// Where a ray first enters a box (centre c, half size s): x the distance, y which axis it crossed (0, 1, 2);
// x is -1 if it misses.
float2 arBox(float3 eye, float3 inv, float3 c, float3 s)
{
    float3 a = (c - s - eye) * inv;
    float3 b = (c + s - eye) * inv;
    float3 near3 = min(a, b);
    float3 far3 = max(a, b);
    float tn = max(max(near3.x, near3.y), near3.z);
    float tf = min(min(far3.x, far3.y), far3.z);
    if (tf < max(tn, 0.0))
        return float2(-1.0, 0.0);
    float axis = near3.x >= near3.y && near3.x >= near3.z ? 0.0 : (near3.y >= near3.z ? 1.0 : 2.0);
    return float2(tn, axis);
}

float3 Render(float2 uv, float2 p)
{
    ArSound = 0.0;
    [unroll]
    for (int part = 0; part < 6; part++)
        ArSound += arPart(0.08 + 0.12 * part) / 6.0;
    ArSince = SongMapped > 0.25 ? BeatPhase : saturate(-log(max(Beat, 0.004)) / 2.75);

    // Level and steady down the canyon; the only lean is a very slow one.
    float along = wrap(Time * 7.0, 512.0 * ArCell);
    float3 eye = float3(0.0, ArEyeHigh + 1.5 * sin(Time * 0.11), along);
    float3 target = float3(2.5 * sin(Time * 0.05), ArEyeHigh - 3.0, along + 40.0);
    float3 ray = cameraRay(eye, target, float2(p.x, -p.y), 1.25, 0.02 * sin(Time * 0.07));

    // The sun, low ahead, wandering a little across the sky.
    float3 sun = normalize(float3(0.18 * sin(Time * 0.013), 0.16, 1.0));
    float toSun = saturate(dot(ray, sun));

    // The sky and the haze: gold toward the sun, rose to the sides, violet overhead, blue low down.
    float mood = 0.5 + 0.5 * sin(Time * 0.021);
    float3 rose = lerp(float3(0.82, 0.42, 0.55), float3(0.64, 0.4, 0.78), mood);
    float3 gold = float3(1.6, 1.02, 0.5);
    float3 deep = float3(0.14, 0.24, 0.66);
    float3 haze = lerp(rose, gold, pow(toSun, 6.0));
    haze = lerp(haze, deep, saturate(-ray.y * 3.6 + 0.1));
    haze = lerp(haze, float3(0.5, 0.46, 0.82), saturate(ray.y * 1.6) * 0.6);

    // The sun's shafts: bright and dark rays fanning out from the sun, swinging to and fro once a bar.
    float3 sunSide = normalize(cross(float3(0.0, 1.0, 0.0), sun));
    float3 sunUp = cross(sun, sunSide);
    float2 offSun = float2(dot(ray, sunSide), dot(ray, sunUp));
    float fan = atan2(offSun.y, offSun.x) + 0.11 * sin(2.0 * PI * BarPhase) + 0.03 * Time * 0.2;
    float2 round2 = float2(cos(fan), sin(fan));
    float shafts = noise(round2 * 4.0 + 3.0) * 0.7 + noise(round2 * 10.0 + 7.0) * 0.3;
    shafts = smoothstep(0.3, 0.85, shafts) * exp(-length(offSun) * 1.6) * smoothstep(0.03, 0.25, length(offSun));
    float bassGlow = arLoud(0.1);
    float3 sunLight = gold * shafts * (0.35 + 0.45 * bassGlow + 0.25 * BeatSwell);

    // Step from block to block along the ray until it enters a tower.
    float2 cell = floor(eye.xz / ArCell);
    float2 way = float2(ray.x < 0.0 ? -1.0 : 1.0, ray.z < 0.0 ? -1.0 : 1.0);
    float2 stride = ArCell / (abs(ray.xz) + 1e-5);
    float2 next = (way * (cell - eye.xz / ArCell) + 0.5 + 0.5 * way) * stride;
    float hitAt = -1.0;
    float hitAxis = 0.0;
    float4 hitTower = float4(0.0, 0.0, 0.0, 0.0);
    float3 hitBox = float3(0.0, 0.0, 0.0);
    float3 hitSize = float3(1.0, 1.0, 1.0);
    float beacons = 0.0;
    int count = qualitySteps(40);
    float3 inv = float3(1.0 / (abs(ray.x) < 1e-6 ? 1e-6 : ray.x), 1.0 / (abs(ray.y) < 1e-6 ? 1e-6 : ray.y),
                        1.0 / (abs(ray.z) < 1e-6 ? 1e-6 : ray.z));
    float pixel = pixelSize() / 1.25;
    // Where the steps run out: hits and beacons fade into the haze before it, so nothing pops in.
    float horizon = min(380.0, count * ArCell / (abs(ray.x) + abs(ray.z) + 1e-3));
    [loop]
    for (int i = 0; i < count; i++)
    {
        float4 tw = arTower(cell);
        if (tw.y > 0.0)
        {
            float2 centre = (cell + 0.5) * ArCell + float2(tw.z, 0.0);

            // Three tiers, each narrower and set back, the top one carrying the crown.
            [unroll]
            for (int k = 0; k < 3; k++)
            {
                float top = tw.y * (k == 0 ? 0.55 : (k == 1 ? 0.8 : 1.0));
                float w = tw.x * (1.0 - 0.22 * k);
                float3 c = float3(centre.x, top * 0.5, centre.y);
                float3 s = float3(w, top * 0.5, w * (0.8 + 0.4 * frac(tw.w * 7.0)));
                float2 hit = arBox(eye, inv, c, s);
                if (hit.x > 0.0 && (hitAt < 0.0 || hit.x < hitAt))
                {
                    hitAt = hit.x;
                    hitAxis = hit.y;
                    hitTower = tw;
                    hitBox = c;
                    hitSize = s;
                }
            }

            // The beacon on the tower's crown: red, blinking on the beat on about half of the towers.
            float3 lamp = float3(centre.x, tw.y + 1.2, centre.y);
            float3 toLamp = lamp - eye;
            float along2 = max(dot(toLamp, ray), 0.0);
            float miss = length(toLamp - ray * along2);
            float blinks = step(0.5, hash(float2(tw.w * 31.0, wrap(BeatCount, 64.0))));
            float lit = 0.35 + 1.4 * blinks * Beat;
            float fogged = exp(-along2 * 0.011);
            float size = max(0.22, 1.6 * pixel * along2);
            beacons += exp(-miss * miss / (size * size)) * (0.22 / size) * lit * fogged * step(along2, hitAt < 0.0 ? 1e5 : hitAt)
                       * (1.0 - smoothstep(0.7 * horizon, horizon, along2));
        }

        if (hitAt > 0.0)
            break;

        // Nothing left to hit once the ray is above every crown or under the ground.
        float entering = min(next.x, next.y);
        if (ray.y > 0.0 && eye.y + ray.y * entering > 106.0)
            break;
        if (ray.y < 0.0 && eye.y + ray.y * entering < 0.0)
            break;

        float2 crossed = next.x < next.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
        next += crossed * stride;
        cell += crossed * way;
        if (min(next.x, next.y) > 380.0)
            break;
    }

    // The haze between here and wherever the ray ends: thicker low down.
    float reach = hitAt > 0.0 ? hitAt : 400.0;
    float3 colour = haze;
    if (hitAt > 0.0)
    {
        float3 at = eye + ray * hitAt;
        float3 normal = float3(0.0, 0.0, 0.0);
        if (hitAxis < 0.5)
            normal.x = at.x > hitBox.x ? 1.0 : -1.0;
        else if (hitAxis < 1.5)
            normal.y = 1.0;
        else
            normal.z = at.z > hitBox.z ? 1.0 : -1.0;

        // The face: dark slate, warmed where the sun grazes it, lit a little by the sky.
        float sunOn = saturate(dot(normal, sun));
        float3 face = float3(0.07, 0.07, 0.11) + float3(0.55, 0.32, 0.2) * sunOn + deep * 0.12 * (0.5 + 0.5 * normal.y);
        // Patterns are laid out on the tower itself and seeded by it, so they stay put however far the flight goes.
        float3 local = at - float3(hitBox.x, 0.0, hitBox.z);
        float2 fuv = abs(normal.x) > 0.5 ? local.zy : (abs(normal.z) > 0.5 ? local.xy : local.xz);
        float seed = hitTower.w * 97.0;
        float sharp = saturate(1.5 - pixel * hitAt * 5.0);

        // Ledges every few floors, catching the light, and the face built up of blocks of slightly different stone.
        face *= 0.85 + 0.25 * lerp(0.12, step(0.88, frac(fuv.y / 3.0)), sharp);
        face *= 0.75 + 0.5 * hash(floor(fuv / float2(2.5, 3.0)) + seed);

        if (normal.y < 0.5)
        {
            // Windows: a fine grid, a few of them lit, in white, ice blue, and amber. Low floors answer the bass,
            // high floors the treble.
            float2 win = floor(fuv * float2(2.6, 2.2));
            float2 inWin = frac(fuv * float2(2.6, 2.2));
            float pane = step(0.25, inWin.x) * step(inWin.x, 0.75) * step(0.3, inWin.y) * step(inWin.y, 0.7);
            float pick = hash(win + seed * 1.3);
            float floorHigh = saturate(at.y / 80.0);
            float loud = arLoud(0.1 + 0.55 * floorHigh);
            float on = (step(0.84, pick) + loud * step(0.76, pick) * step(pick, 0.84)) * saturate(1.6 - hitAt / 160.0) + step(0.84, pick) * 0.35;
            float3 tint = pick > 0.97 ? float3(1.6, 1.0, 0.45) : (pick > 0.93 ? float3(0.6, 1.1, 1.6) : float3(1.3, 1.25, 1.2));
            float twinkle = 0.55 + 0.45 * sin(Time * (1.0 + 3.0 * frac(pick * 13.0)) + pick * 40.0);

            // The band of light that climbs each tower on every beat, from its foot to its crown.
            float climb = at.y - ArSince * hitTower.y * 1.05;
            float band = exp(-climb * climb / 10.0) * (1.0 - ArSince) * smoothstep(0.0, 0.06, ArSince) * (0.7 + 0.5 * Intensity);
            float3 accent = lerp(float3(1.5, 0.35, 0.8), float3(0.3, 0.9, 1.6), frac(hitTower.w * 3.0));

            face += tint * lerp(0.02, pane * on * twinkle, sharp) * (0.5 + 1.1 * loud);
            face += accent * band * (0.3 + 2.4 * pane);

            // Gold signs on some towers' sides, their stripes glowing with the music.
            float hasSign = step(0.7, frac(hitTower.w * 5.3));
            float signY = hitTower.y * (0.35 + 0.3 * frac(hitTower.w * 11.0));
            float inSign = hasSign * step(abs(at.y - signY), 1.4) * step(abs(at.x - hitBox.x) + abs(at.z - hitBox.z), hitSize.x * 1.6);
            float stripes = lerp(0.55, step(0.45, frac((at.y - signY) * 1.6)), sharp);
            face = lerp(face, float3(1.6, 1.05, 0.2) * (0.6 + 0.6 * stripes) * (0.7 + 0.4 * BeatSwell), inSign * 0.9);
        }

        colour = face;
    }

    // Haze laid over the scene: thicker near the ground and with distance.
    float lowDown = exp(-max(eye.y + ray.y * reach * 0.5, 0.0) * 0.012);
    float thick = 1.0 - exp(-reach * (0.0035 + 0.009 * lowDown));
    if (hitAt > 0.0)
        thick = max(thick, smoothstep(0.7 * horizon, horizon, hitAt));
    colour = lerp(colour, haze, thick);
    colour += sunLight * thick;

    // The sun itself, and its glow, which swells gently with each beat.
    colour += gold * (pow(toSun, 900.0) * 3.0 + pow(toSun, 40.0) * (0.35 + 0.15 * BeatSwell)) * (hitAt > 0.0 ? thick : 1.0);
    colour += float3(1.7, 0.18, 0.12) * beacons;

    return colour * (1.0 - dot(uv - 0.5, uv - 0.5) * 0.5);
}
