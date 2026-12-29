#ifndef HUD_VISOR_INCLUDED
#define HUD_VISOR_INCLUDED

// Bends the flat visor plane onto the curved visor at draw time, so widgets can lay out flat and
// still move freely. The formula must stay identical to Hud.Core.VisorSurface.Bend, which the
// ray-caster uses: if they drift apart, buttons are hit beside where they are drawn.
//
// Surface space is measured in rig units, where VisorSurface takes canvas units (1000 per rig unit).
// Requires UnityCG.cginc.

float4x4 _HudVisorWorldToSurface;
float4x4 _HudVisorSurfaceToWorld;
float _HudVisorRadius;

// Flat world position to bent world position. The normal becomes the glass's normal at that point.
// Before the rig has set the globals the radius is 0 and both pass through unchanged.
float3 HudVisorBend(float3 worldPosition, inout float3 worldNormal)
{
    if (_HudVisorRadius <= 0.0) return worldPosition;

    float3 flatPoint = mul(_HudVisorWorldToSurface, float4(worldPosition, 1.0)).xyz;
    float sinYaw, cosYaw, sinPitch, cosPitch;
    sincos(flatPoint.x / _HudVisorRadius, sinYaw, cosYaw);
    sincos(flatPoint.y / _HudVisorRadius, sinPitch, cosPitch);

    float3 direction = float3(sinYaw * cosPitch, sinPitch, cosYaw * cosPitch);
    float3 bent = (_HudVisorRadius + flatPoint.z) * direction;
    bent.z -= _HudVisorRadius;

    worldNormal = normalize(mul((float3x3)_HudVisorSurfaceToWorld, direction));
    return mul(_HudVisorSurfaceToWorld, float4(bent, 1.0)).xyz;
}

float3 HudVisorBend(float3 worldPosition)
{
    float3 unusedNormal = float3(0.0, 0.0, 1.0);
    return HudVisorBend(worldPosition, unusedNormal);
}

#endif
