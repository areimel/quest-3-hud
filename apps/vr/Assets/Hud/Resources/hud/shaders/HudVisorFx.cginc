#ifndef HUD_VISOR_FX_INCLUDED
#define HUD_VISOR_FX_INCLUDED

// The visor effects shared by both HUD shaders, driven by globals that Hud.VisorEffects sets. With
// every global at zero each function leaves its input as it was. Positions, seeds and hashes stay in
// float: half is too coarse for them on a mobile GPU.
//
// Include after HudVisor.cginc.

float4 _HudFxLight;    // sprite emission, text emission, surge
float4 _HudFxScan;     // sprite depth, text depth, lines per rig unit, grain
float4 _HudFxGrain;    // seed x, seed y, cells per rig unit
float4 _HudFxFringe;   // most pixels of split, start radius, 1 / (1 - start)
float4 _HudFxPulse;    // level, shift in rig units, bands per rig unit, seed

// Without sin(), which differs between GPUs.
float HudFxHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// Where a flat world position lies on the visor's surface, in rig units.
float2 HudFxSurface(float3 flatWorld)
{
    return mul(_HudVisorWorldToSurface, float4(flatWorld, 1.0)).xy;
}

// Shifts some horizontal bands sideways during a pulse. Call before HudVisorBend.
float3 HudFxSlice(float3 flatWorld)
{
    float amount = _HudFxPulse.x * _HudFxPulse.y;
    if (amount <= 0.0) return flatWorld;

    float band = floor(HudFxSurface(flatWorld).y * _HudFxPulse.z);
    float n = HudFxHash(float2(band, _HudFxPulse.w));
    float shift = n > 0.55 ? (n - 0.775) * 4.4 * amount : 0.0;
    float3 right = float3(_HudVisorSurfaceToWorld._m00, _HudVisorSurfaceToWorld._m10, _HudVisorSurfaceToWorld._m20);
    return flatWorld + right * shift;
}

// Fragment only. Fades out before the lines get fine enough to alias.
half HudFxScanline(float y, half amplitude)
{
    float p = y * _HudFxScan.z;
    half fade = saturate(1.5 - 3.0 * fwidth(p));
    return 1.0 - amplitude * fade * (0.5 + 0.5 * cos(6.2831853 * p));
}

half HudFxGrain(float2 pos)
{
    return (HudFxHash(floor(pos * _HudFxGrain.z) + _HudFxGrain.xy) - 0.5) * 2.0 * _HudFxScan.w;
}

// 0 in the middle of the visor, rising towards its edge.
half HudFxRim(float2 pos)
{
    return saturate((length(pos) - _HudFxFringe.y) * _HudFxFringe.z);
}

// Takes and returns premultiplied colour. Emission lowers alpha in step with brightness, so bright
// pixels add light while dark patches, halos and plates still cover the room.
half4 HudFxFinish(half4 c, float y, half scan, half emission, half grain, half amount)
{
    c.rgb *= HudFxScanline(y, scan * amount) * (1.0 + _HudFxPulse.x * _HudFxLight.z * amount) * (1.0 + grain * amount);
    c.a -= emission * amount * min(c.a, max(c.r, max(c.g, c.b)));
    return c;
}

#endif
