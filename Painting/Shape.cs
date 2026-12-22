using System.Numerics;

namespace Drip;

// Triangles in a bounding box tree. Holds no Unity types, so it can be built on a worker thread.
sealed class Shape
{
    struct Node
    {
        public Vector3 Min, Max;
        // A leaf holds Count triangles from First on, an inner node has its children at First and First + 1.
        public int First, Count;
    }

    const int Leaf = 4;
    readonly Vector3[] points;
    readonly int[] faces;
    readonly List<Node> nodes = new();

    public Vector3 Min => nodes[0].Min;
    public Vector3 Max => nodes[0].Max;
    public bool Empty => faces.Length == 0;

    public Shape(Vector3[] points, int[] triangles)
    {
        this.points = points;
        int count = triangles.Length / 3;
        faces = new int[count * 3];
        if (count == 0) return;
        var order = new int[count];
        var centers = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
            centers[i] = (points[triangles[i * 3]] + points[triangles[i * 3 + 1]] + points[triangles[i * 3 + 2]]) / 3;
        }
        nodes.Add(new Node { First = 0, Count = count });
        for (int n = 0; n < nodes.Count; n++)
        {
            var node = nodes[n];
            node.Min = new Vector3(float.MaxValue);
            node.Max = new Vector3(float.MinValue);
            Vector3 low = node.Min, high = node.Max;
            for (int i = node.First; i < node.First + node.Count; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    var p = points[triangles[order[i] * 3 + k]];
                    node.Min = Vector3.Min(node.Min, p);
                    node.Max = Vector3.Max(node.Max, p);
                }
                low = Vector3.Min(low, centers[order[i]]);
                high = Vector3.Max(high, centers[order[i]]);
            }
            if (node.Count > Leaf)
            {
                var size = high - low;
                int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
                float middle = (Axis(low, axis) + Axis(high, axis)) / 2;
                int left = node.First, right = node.First + node.Count - 1;
                while (left <= right)
                {
                    if (Axis(centers[order[left]], axis) < middle) left++;
                    else { (order[left], order[right]) = (order[right], order[left]); right--; }
                }
                int half = left - node.First;
                // Triangles sharing one center cannot be split by position.
                if (half == 0 || half == node.Count) half = node.Count / 2;
                int children = nodes.Count;
                nodes.Add(new Node { First = node.First, Count = half });
                nodes.Add(new Node { First = node.First + half, Count = node.Count - half });
                node.First = children;
                node.Count = 0;
            }
            nodes[n] = node;
        }
        for (int i = 0; i < count; i++)
            for (int k = 0; k < 3; k++) faces[i * 3 + k] = triangles[order[i] * 3 + k];
    }

    static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    public void Corners(int triangle, out Vector3 a, out Vector3 b, out Vector3 c)
    {
        a = points[faces[triangle * 3]];
        b = points[faces[triangle * 3 + 1]];
        c = points[faces[triangle * 3 + 2]];
    }

    // The nearest triangle whose front faces the ray. The normal is not normalized.
    public bool Raycast(Vector3 origin, Vector3 direction, float limit, out float distance, out Vector3 normal)
    {
        distance = limit;
        normal = default;
        bool found = false;
        var inverse = new Vector3(Inverse(direction.X), Inverse(direction.Y), Inverse(direction.Z));
        Span<int> stack = stackalloc int[128];
        int top = 0;
        stack[top++] = 0;
        while (top > 0)
        {
            var node = nodes[stack[--top]];
            var a = (node.Min - origin) * inverse;
            var b = (node.Max - origin) * inverse;
            var near = Vector3.Min(a, b);
            var far = Vector3.Max(a, b);
            float enter = Math.Max(Math.Max(near.X, near.Y), Math.Max(near.Z, 0));
            float leave = Math.Min(Math.Min(far.X, far.Y), Math.Min(far.Z, distance));
            // The slack keeps flat boxes, whose two planes coincide, from being lost to rounding.
            if (enter > leave * 1.00001f + 1e-5f) continue;
            if (node.Count == 0)
            {
                if (top + 2 > stack.Length) continue;
                stack[top++] = node.First;
                stack[top++] = node.First + 1;
                continue;
            }
            for (int i = node.First; i < node.First + node.Count; i++)
            {
                Corners(i, out var p, out var q, out var r);
                Vector3 e1 = q - p, e2 = r - p;
                var cross = Vector3.Cross(e1, e2);
                float facing = -Vector3.Dot(direction, cross);
                if (facing <= 1e-20f) continue;
                var offset = origin - p;
                float t = Vector3.Dot(offset, cross) / facing;
                if (t < 0 || t >= distance) continue;
                var side = Vector3.Cross(offset, -direction);
                float u = -Vector3.Dot(e2, side) / facing, v = Vector3.Dot(e1, side) / facing;
                // The tolerance closes the seam between two triangles sharing an edge.
                if (u < -1e-5f || v < -1e-5f || u + v > 1.00001f) continue;
                distance = t;
                normal = cross;
                found = true;
            }
        }
        return found;
    }

    static float Inverse(float v) => 1 / (Math.Abs(v) < 1e-12f ? 1e-12f : v);

    public void Query(Vector3 min, Vector3 max, List<int> found)
    {
        found.Clear();
        Span<int> stack = stackalloc int[128];
        int top = 0;
        stack[top++] = 0;
        while (top > 0)
        {
            var node = nodes[stack[--top]];
            if (node.Min.X > max.X || node.Min.Y > max.Y || node.Min.Z > max.Z ||
                node.Max.X < min.X || node.Max.Y < min.Y || node.Max.Z < min.Z) continue;
            if (node.Count == 0)
            {
                if (top + 2 > stack.Length) continue;
                stack[top++] = node.First;
                stack[top++] = node.First + 1;
                continue;
            }
            for (int i = node.First; i < node.First + node.Count; i++) found.Add(i);
        }
    }
}
