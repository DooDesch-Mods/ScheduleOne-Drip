using UnityEngine;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.NPCs;
using Avatar = Il2CppScheduleOne.AvatarFramework.Avatar;

namespace Drip;

static class Targets
{
    static readonly int Invisible = LayerMask.NameToLayer("Invisible");
    static bool Body(Component c) => c.GetComponentInParent<Player>() != null ||
        c.GetComponentInParent<NPC>() != null || c.GetComponentInParent<Avatar>() != null;

    static bool Supports(Renderer renderer, Vector3 point)
    {
        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
           renderer.gameObject.layer == Invisible || renderer.name == "Drip pigment" || renderer.name == "Drip water" ||
           renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;
        var bounds = renderer.bounds;
        bounds.Expand(.045f);
        return bounds.Contains(point);
    }

    public static bool Visible(Collider c, Vector3 point)
    {
        if (c == null || c.isTrigger || c.gameObject.layer == Invisible || Body(c)) return false;
        if (c.TryCast<TerrainCollider>() != null)
        {
            var terrain = c.GetComponent<Terrain>();
            return terrain != null && terrain.enabled && terrain.drawHeightmap;
        }
        if (Supports(c.GetComponent<MeshRenderer>(), point)) return true;
        // A separate collision child can share a parent with a visible prop mesh.
        var t = c.transform;
        for (int i = 0; t != null && i < 2; i++, t = t.parent)
        {
            if (i > 0 && (t.parent == null || t.childCount > 32)) break;
            if (i > 0 && Supports(t.GetComponent<MeshRenderer>(), point)) return true;
            if (t.childCount > 32) continue;
            for (int j = 0; j < t.childCount; j++)
            {
                var child = t.GetChild(j);
                if (child == c.transform || child.name == "Drip pigment") continue;
                var mesh = child.GetComponent<MeshRenderer>();
                if (Supports(mesh, point) && !Body(mesh)) return true;
            }
        }
        return false;
    }

    public static bool Aim(Ray ray, out RaycastHit best)
    {
        best = default;
        float limit = 3.8f;
        bool found = false;
        foreach (var hit in Physics.RaycastAll(ray, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= limit || !Visible(hit.collider, hit.point)) continue;
            best = hit;
            limit = hit.distance;
            found = true;
        }
        return found;
    }
}
