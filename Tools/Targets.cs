using UnityEngine;

namespace Drip;

static class Targets
{
    static readonly int Invisible = LayerMask.NameToLayer("Invisible");
    static bool Supports(MeshRenderer renderer, Vector3 point, bool unreadable)
    {
        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
           renderer.gameObject.layer == Invisible || renderer.name == "Drip pigment" || renderer.name == "Drip water" ||
           renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;
        if (unreadable && !Surfaces.Unreadable(renderer)) return false;
        var bounds = renderer.bounds;
        bounds.Expand(.045f);
        return bounds.Contains(point);
    }

    // Whether something is drawn where a collider was hit. With unreadable set, only a model that could not be read counts.
    public static bool Visible(Collider c, Vector3 point, bool unreadable)
    {
        if (c == null || c.isTrigger || c.gameObject.layer == Invisible || Surfaces.Body(c)) return false;
        if (c.TryCast<TerrainCollider>() != null)
        {
            var terrain = c.GetComponent<Terrain>();
            return terrain != null && terrain.enabled && terrain.drawHeightmap;
        }
        if (Supports(c.GetComponent<MeshRenderer>(), point, unreadable)) return true;
        // A separate collision child can share a parent with a visible prop mesh.
        var t = c.transform;
        for (int i = 0; t != null && i < 2; i++, t = t.parent)
        {
            if (i > 0 && (t.parent == null || t.childCount > 32)) break;
            if (i > 0 && Supports(t.GetComponent<MeshRenderer>(), point, unreadable)) return true;
            if (t.childCount > 32) continue;
            for (int j = 0; j < t.childCount; j++)
            {
                var child = t.GetChild(j);
                if (child == c.transform || child.name == "Drip pigment") continue;
                var mesh = child.GetComponent<MeshRenderer>();
                if (Supports(mesh, point, unreadable) && !Surfaces.Body(mesh)) return true;
            }
        }
        return false;
    }

    // The model in front of the ray, or the collider where no model can be read, such as terrain.
    public static bool Aim(Ray ray, out Hit best)
    {
        bool found = Surfaces.Cast(ray, Surfaces.Reach, out best);
        float limit = found ? best.Distance : Surfaces.Reach;
        foreach (var hit in Physics.RaycastAll(ray, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= limit) continue;
            var collider = hit.collider;
            if (collider.TryCast<TerrainCollider>() == null && !Surfaces.AnyUnreadable) continue;
            if (!Visible(collider, hit.point, true)) continue;
            best = Surfaces.Get(collider).From(hit, ray.origin);
            limit = hit.distance;
            found = true;
        }
        return found;
    }
}
