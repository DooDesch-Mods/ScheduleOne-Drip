using UnityEngine;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.DevUtilities;
using GameInput = Il2CppScheduleOne.GameInput;

namespace Drip;

public sealed partial class Mod
{
    PlayerCamera dragCamera;
    Vector2 pointer, contact;
    Vector3 velocity, lastContact;
    Collider lastSurface;
    float glide, turn, pressSpeed, reach;
    Quaternion lastRotation;
    Vector3 lastPosition, lastSize;

    void ReleaseDrag()
    {
        if (dragCamera != null) paint?.Contact(Vector3.zero, 0);
        if (dragCamera != null && dragCamera.activeUIElements.Count == 0)
        {
            dragCamera.SetCanLook(true);
            dragCamera.LockMouse();
        }
        dragCamera = null;
        pointer = contact = Vector2.zero;
    }

    bool DragAim(PlayerCamera pc, Camera cam, Ray ray, bool down, float dt, out RaycastHit h)
    {
#if DEBUG
        if(shopStep==3) return Targets.Aim(ray,out h);
#endif
        if (!down)
        {
            ReleaseDrag();
            return Targets.Aim(ray, out h);
        }
        if (dragCamera == null)
        {
            if (!Targets.Aim(ray, out h)) return false;
            pc.SetCanLook(false);
            if (pc.CanLook) return false;
            if (Singleton<Il2CppScheduleOne.UI.HUD>.InstanceExists)
                Singleton<Il2CppScheduleOne.UI.HUD>.Instance.SetCrosshairVisible(false);
            dragCamera = pc;
            return true;
        }
        var delta = GameInput.CameraAxis;
        if (Singleton<Settings>.InstanceExists) delta *= Singleton<Settings>.Instance.LookSensitivity;
#if DEBUG
        if(gestureTest) delta=gestureDelta;
        if(benchActive) delta=benchDelta;
#endif
        float halfHeight = Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
        pointer += delta * Mathf.Deg2Rad;
        pointer.x = Mathf.Clamp(pointer.x, -halfHeight * cam.aspect * .88f, halfHeight * cam.aspect * .88f);
        pointer.y = Mathf.Clamp(pointer.y, -halfHeight * .84f, halfHeight * .84f);
        // Keep the tool and the actual cleaning point on the very same spring.
        contact = Vector2.Lerp(contact, pointer, 1 - Mathf.Exp(-38 * dt));
        ray.direction = cam.transform.TransformDirection(new Vector3(contact.x, contact.y, 1).normalized);
        return Targets.Aim(ray, out h);
    }

    void PlacePad(Transform cam, bool touching, RaycastHit hit, float dt)
    {
        var t = sponge.transform;
        var rest = new Vector3(.173f, -.135f + .003f * Mathf.Sin(Time.time * 3), .345f);
        var idle = Quaternion.Euler(-28, 16, -12);
        float speed = 0;
        if (touching)
        {
            var n = hit.normal;
            var delta = hit.point - lastContact;
            if (lastSurface == hit.collider && delta.sqrMagnitude < .36f && dt > 0)
                velocity = Vector3.Lerp(velocity, Vector3.ProjectOnPlane(delta, n) / dt, 1 - Mathf.Exp(-21 * dt));
            else velocity = Vector3.zero;
            lastContact = hit.point;
            lastSurface = hit.collider;
            speed = Mathf.Clamp01(velocity.magnitude * 1.35f);
            var right = Vector3.ProjectOnPlane(cam.right, n).normalized;
            if (right.sqrMagnitude < .01f) right = Vector3.Cross(n, cam.up).normalized;
            var forward = Vector3.Cross(right, n);
            float across = Mathf.Clamp(Vector3.Dot(velocity, right), -1, 1);
            float along = Mathf.Clamp(Vector3.Dot(velocity, forward), -1, 1);
            turn = Mathf.Lerp(turn, across * 14 + along * 6, 1 - Mathf.Exp(-14 * dt));
            var rotation = Quaternion.LookRotation(forward, n) * Quaternion.Euler(along * 3, -turn, -across * 3);
            lastRotation = Quaternion.Inverse(cam.rotation) * rotation;
            compression = Mathf.SmoothDamp(compression, .58f + .42f * speed, ref pressSpeed, .065f, 100, dt);
            lastSize = new Vector3(1.48f + compression * .14f, 1.52f - .54f * compression, 1.73f + .2f * compression);
            float lift = .024f * lastSize.y + .001f + .003f * speed;
            lastPosition = cam.InverseTransformPoint(hit.point + n * lift);
        }
        else
        {
            lastSurface = null;
            velocity = Vector3.zero;
            turn = 0;
            compression = pressSpeed = 0;
        }
        reach = Mathf.MoveTowards(reach, touching ? 1 : 0, dt * (touching ? 12 : 8));
        paint.Contact(hit.point, touching ? reach : 0);
        float blend = Mathf.SmoothStep(0, 1, reach);
        t.localPosition = Vector3.Lerp(rest, lastPosition, blend);
        t.localRotation = reach == 0 ? idle : Quaternion.Slerp(idle, lastRotation, blend);
        t.localScale = Vector3.Lerp(Vector3.one, lastSize, blend);
        glide = Mathf.Lerp(glide, speed, 1 - Mathf.Exp(-20 * dt));
        if (scrub != null)
        {
            scrub.Source.pitch = .82f + glide * .34f;
            float gain = (Time.time < sudsUntil ? .135f : .08f) * (.18f + .82f * glide);
            scrub.Update(touching, gain, 1.6f, dt);
        }
    }
}
