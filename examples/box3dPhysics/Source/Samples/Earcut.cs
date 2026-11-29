// ISC License, Copyright (c) 2015 Mapbox
// C# port of samples/earcut.h (mapbox earcut.hpp polygon triangulation), used by the joint samples.
// Same algorithm, same node order and same output order as the C++ header. The C++ object pool is
// replaced by plain managed nodes: triangulation runs once at sample setup, never per frame.

namespace Box3DSamples.Samples;

/// <summary>A polygon point (C++: std::array&lt;double, 2&gt;).</summary>
public readonly struct EarcutPoint
{
    public readonly double x;
    public readonly double y;
    public EarcutPoint(double x, double y) { this.x = x; this.y = y; }
}

public static class Earcut
{
    /// <summary>
    /// mapbox::earcut&lt;uint32_t&gt;(polygon): polygon[0] is the outer ring, the rest are holes.
    /// Returns triangle vertex indices into the concatenated rings.
    /// </summary>
    public static List<uint> Triangulate(IReadOnlyList<IReadOnlyList<EarcutPoint>> polygon)
    {
        var earcut = new EarcutImpl();
        earcut.Run(polygon);
        return earcut.indices;
    }

    sealed class Node
    {
        public Node(uint index, double x_, double y_) { i = index; x = x_; y = y_; }

        public readonly uint i;
        public readonly double x;
        public readonly double y;

        // previous and next vertice nodes in a polygon ring
        public Node? prev;
        public Node? next;

        // z-order curve value
        public int z;

        // previous and next nodes in z-order
        public Node? prevZ;
        public Node? nextZ;

        // indicates whether this is a steiner point
        public bool steiner;
    }

    sealed class EarcutImpl
    {
        public List<uint> indices = new();
        public int vertices;

        bool hashing;
        double minX, maxX;
        double minY, maxY;
        double inv_size;

        public void Run(IReadOnlyList<IReadOnlyList<EarcutPoint>> points)
        {
            // reset
            indices.Clear();
            vertices = 0;

            if (points.Count == 0) return;

            double x;
            double y;
            int threshold = 80;
            int len = 0;

            for (int i = 0; threshold >= 0 && i < points.Count; i++)
            {
                threshold -= points[i].Count;
                len += points[i].Count;
            }

            // estimate size of indices
            indices.Capacity = len + points[0].Count;

            Node? outerNode = LinkedList(points[0], true);
            if (outerNode == null || outerNode.prev == outerNode.next) return;

            if (points.Count > 1) outerNode = EliminateHoles(points, outerNode);

            // if the shape is not too simple, we'll use z-order curve hash later; calculate polygon bbox
            hashing = threshold < 0;
            if (hashing)
            {
                Node p = outerNode.next!;
                minX = maxX = outerNode.x;
                minY = maxY = outerNode.y;
                do
                {
                    x = p.x;
                    y = p.y;
                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x);
                    maxY = Math.Max(maxY, y);
                    p = p.next!;
                } while (p != outerNode);

                // minX, minY and size are later used to transform coords into integers for z-order calculation
                inv_size = Math.Max(maxX - minX, maxY - minY);
                inv_size = inv_size != .0 ? (1.0 / inv_size) : .0;
            }

            EarcutLinked(outerNode);
        }

        // create a circular doubly linked list from polygon points in the specified winding order
        Node? LinkedList(IReadOnlyList<EarcutPoint> points, bool clockwise)
        {
            double sum = 0;
            int len = points.Count;
            int i, j;
            Node? last = null;

            // calculate original winding order of a polygon ring
            for (i = 0, j = len > 0 ? len - 1 : 0; i < len; j = i++)
            {
                EarcutPoint p1 = points[i];
                EarcutPoint p2 = points[j];
                double p20 = p2.x;
                double p10 = p1.x;
                double p11 = p1.y;
                double p21 = p2.y;
                sum += (p20 - p10) * (p11 + p21);
            }

            // link points into circular doubly-linked list in the specified winding order
            if (clockwise == (sum > 0))
            {
                for (i = 0; i < len; i++) last = InsertNode(vertices + i, points[i], last);
            }
            else
            {
                for (i = len; i-- > 0;) last = InsertNode(vertices + i, points[i], last);
            }

            if (last != null && Equals(last, last.next!))
            {
                RemoveNode(last);
                last = last.next;
            }

            vertices += len;

            return last;
        }

        // eliminate colinear or duplicate points
        Node FilterPoints(Node start, Node? end = null)
        {
            if (end == null) end = start;

            Node p = start;
            bool again;
            do
            {
                again = false;

                if (!p.steiner && (Equals(p, p.next!) || Area(p.prev!, p, p.next!) == 0))
                {
                    RemoveNode(p);
                    p = end = p.prev!;

                    if (p == p.next) break;
                    again = true;
                }
                else
                {
                    p = p.next!;
                }
            } while (again || p != end);

            return end;
        }

        // main ear slicing loop which triangulates a polygon (given as a linked list)
        void EarcutLinked(Node? ear, int pass = 0)
        {
            if (ear == null) return;

            // interlink polygon nodes in z-order
            if (pass == 0 && hashing) IndexCurve(ear);

            Node stop = ear;
            Node prev;
            Node next;

            // iterate through ears, slicing them one by one
            while (ear.prev != ear.next)
            {
                prev = ear.prev!;
                next = ear.next!;

                if (hashing ? IsEarHashed(ear) : IsEar(ear))
                {
                    // cut off the triangle
                    indices.Add(prev.i);
                    indices.Add(ear.i);
                    indices.Add(next.i);

                    RemoveNode(ear);

                    // skipping the next vertice leads to less sliver triangles
                    ear = next.next!;
                    stop = next.next!;

                    continue;
                }

                ear = next;

                // if we looped through the whole remaining polygon and can't find any more ears
                if (ear == stop)
                {
                    // try filtering points and slicing again
                    if (pass == 0) EarcutLinked(FilterPoints(ear), 1);

                    // if this didn't work, try curing all small self-intersections locally
                    else if (pass == 1)
                    {
                        ear = CureLocalIntersections(FilterPoints(ear));
                        EarcutLinked(ear, 2);

                        // as a last resort, try splitting the remaining polygon into two
                    }
                    else if (pass == 2) SplitEarcut(ear);

                    break;
                }
            }
        }

        // check whether a polygon node forms a valid ear with adjacent nodes
        bool IsEar(Node ear)
        {
            Node a = ear.prev!;
            Node b = ear;
            Node c = ear.next!;

            if (Area(a, b, c) >= 0) return false; // reflex, can't be an ear

            // now make sure we don't have other points inside the potential ear
            Node p = ear.next!.next!;

            while (p != ear.prev)
            {
                if (PointInTriangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) &&
                    Area(p.prev!, p, p.next!) >= 0) return false;
                p = p.next!;
            }

            return true;
        }

        bool IsEarHashed(Node ear)
        {
            Node a = ear.prev!;
            Node b = ear;
            Node c = ear.next!;

            if (Area(a, b, c) >= 0) return false; // reflex, can't be an ear

            // triangle bbox; min & max are calculated like this for speed
            double minTX = Math.Min(a.x, Math.Min(b.x, c.x));
            double minTY = Math.Min(a.y, Math.Min(b.y, c.y));
            double maxTX = Math.Max(a.x, Math.Max(b.x, c.x));
            double maxTY = Math.Max(a.y, Math.Max(b.y, c.y));

            // z-order range for the current triangle bbox;
            int minZ = ZOrder(minTX, minTY);
            int maxZ = ZOrder(maxTX, maxTY);

            // first look for points inside the triangle in increasing z-order
            Node? p = ear.nextZ;

            while (p != null && p.z <= maxZ)
            {
                if (p != ear.prev && p != ear.next &&
                    PointInTriangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) &&
                    Area(p.prev!, p, p.next!) >= 0) return false;
                p = p.nextZ;
            }

            // then look for points in decreasing z-order
            p = ear.prevZ;

            while (p != null && p.z >= minZ)
            {
                if (p != ear.prev && p != ear.next &&
                    PointInTriangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) &&
                    Area(p.prev!, p, p.next!) >= 0) return false;
                p = p.prevZ;
            }

            return true;
        }

        // go through all polygon nodes and cure small local self-intersections
        Node CureLocalIntersections(Node start)
        {
            Node p = start;
            do
            {
                Node a = p.prev!;
                Node b = p.next!.next!;

                // a self-intersection where edge (v[i-1],v[i]) intersects (v[i+1],v[i+2])
                if (!Equals(a, b) && Intersects(a, p, p.next!, b) && LocallyInside(a, b) && LocallyInside(b, a))
                {
                    indices.Add(a.i);
                    indices.Add(p.i);
                    indices.Add(b.i);

                    // remove two nodes involved
                    RemoveNode(p);
                    RemoveNode(p.next!);

                    p = start = b;
                }
                p = p.next!;
            } while (p != start);

            return FilterPoints(p);
        }

        // try splitting polygon into two and triangulate them independently
        void SplitEarcut(Node start)
        {
            // look for a valid diagonal that divides the polygon into two
            Node a = start;
            do
            {
                Node b = a.next!.next!;
                while (b != a.prev)
                {
                    if (a.i != b.i && IsValidDiagonal(a, b))
                    {
                        // split the polygon in two by the diagonal
                        Node c = SplitPolygon(a, b);

                        // filter colinear points around the cuts
                        a = FilterPoints(a, a.next);
                        c = FilterPoints(c, c.next);

                        // run earcut on each half
                        EarcutLinked(a);
                        EarcutLinked(c);
                        return;
                    }
                    b = b.next!;
                }
                a = a.next!;
            } while (a != start);
        }

        // link every hole into the outer loop, producing a single-ring polygon without holes
        Node EliminateHoles(IReadOnlyList<IReadOnlyList<EarcutPoint>> points, Node outerNode)
        {
            int len = points.Count;

            var queue = new List<Node>();
            for (int i = 1; i < len; i++)
            {
                Node? list = LinkedList(points[i], false);
                if (list != null)
                {
                    if (list == list.next) list.steiner = true;
                    queue.Add(GetLeftmost(list));
                }
            }
            queue.Sort((a, b) => a.x < b.x ? -1 : (b.x < a.x ? 1 : 0));

            // process holes from left to right
            for (int i = 0; i < queue.Count; i++)
            {
                outerNode = EliminateHole(queue[i], outerNode);
                outerNode = FilterPoints(outerNode, outerNode.next);
            }

            return outerNode;
        }

        // find a bridge between vertices that connects hole with an outer ring and and link it
        Node EliminateHole(Node hole, Node outerNode)
        {
            Node? bridge = FindHoleBridge(hole, outerNode);
            if (bridge == null)
            {
                return outerNode;
            }

            Node bridgeReverse = SplitPolygon(bridge, hole);

            // filter collinear points around the cuts
            Node filteredBridge = FilterPoints(bridge, bridge.next);
            FilterPoints(bridgeReverse, bridgeReverse.next);

            // Check if input node was removed by the filtering
            return outerNode == bridge ? filteredBridge : outerNode;
        }

        // David Eberly's algorithm for finding a bridge between hole and outer polygon
        Node? FindHoleBridge(Node hole, Node outerNode)
        {
            Node p = outerNode;
            double hx = hole.x;
            double hy = hole.y;
            double qx = double.NegativeInfinity;
            Node? m = null;

            // find a segment intersected by a ray from the hole's leftmost Vertex to the left;
            // segment's endpoint with lesser x will be potential connection Vertex
            do
            {
                if (hy <= p.y && hy >= p.next!.y && p.next.y != p.y)
                {
                    double x = p.x + (hy - p.y) * (p.next.x - p.x) / (p.next.y - p.y);
                    if (x <= hx && x > qx)
                    {
                        qx = x;
                        if (x == hx)
                        {
                            if (hy == p.y) return p;
                            if (hy == p.next.y) return p.next;
                        }
                        m = p.x < p.next.x ? p : p.next;
                    }
                }
                p = p.next!;
            } while (p != outerNode);

            if (m == null) return null;

            if (hx == qx) return m; // hole touches outer segment; pick leftmost endpoint

            // look for points inside the triangle of hole Vertex, segment intersection and endpoint;
            // if there are no points found, we have a valid connection;
            // otherwise choose the Vertex of the minimum angle with the ray as connection Vertex

            Node stop = m;
            double tanMin = double.PositiveInfinity;
            double tanCur = 0;

            p = m;
            double mx = m.x;
            double my = m.y;

            do
            {
                if (hx >= p.x && p.x >= mx && hx != p.x &&
                    PointInTriangle(hy < my ? hx : qx, hy, mx, my, hy < my ? qx : hx, hy, p.x, p.y))
                {
                    tanCur = Math.Abs(hy - p.y) / (hx - p.x); // tangential

                    if (LocallyInside(p, hole) &&
                        (tanCur < tanMin || (tanCur == tanMin && (p.x > m.x || SectorContainsSector(m, p)))))
                    {
                        m = p;
                        tanMin = tanCur;
                    }
                }

                p = p.next!;
            } while (p != stop);

            return m;
        }

        // whether sector in vertex m contains sector in vertex p in the same coordinates
        bool SectorContainsSector(Node m, Node p)
        {
            return Area(m.prev!, m, p.prev!) < 0 && Area(p.next!, m, m.next!) < 0;
        }

        // interlink polygon nodes in z-order
        void IndexCurve(Node start)
        {
            Node p = start;

            do
            {
                p.z = p.z != 0 ? p.z : ZOrder(p.x, p.y);
                p.prevZ = p.prev;
                p.nextZ = p.next;
                p = p.next!;
            } while (p != start);

            p.prevZ!.nextZ = null;
            p.prevZ = null;

            SortLinked(p);
        }

        // Simon Tatham's linked list merge sort algorithm
        // http://www.chiark.greenend.org.uk/~sgtatham/algorithms/listsort.html
        Node? SortLinked(Node? list)
        {
            Node? p;
            Node? q;
            Node e;
            Node? tail;
            int i, numMerges, pSize, qSize;
            int inSize = 1;

            for (;;)
            {
                p = list;
                list = null;
                tail = null;
                numMerges = 0;

                while (p != null)
                {
                    numMerges++;
                    q = p;
                    pSize = 0;
                    for (i = 0; i < inSize; i++)
                    {
                        pSize++;
                        q = q.nextZ;
                        if (q == null) break;
                    }

                    qSize = inSize;

                    while (pSize > 0 || (qSize > 0 && q != null))
                    {
                        if (pSize == 0)
                        {
                            e = q!;
                            q = q!.nextZ;
                            qSize--;
                        }
                        else if (qSize == 0 || q == null)
                        {
                            e = p!;
                            p = p!.nextZ;
                            pSize--;
                        }
                        else if (p!.z <= q.z)
                        {
                            e = p;
                            p = p.nextZ;
                            pSize--;
                        }
                        else
                        {
                            e = q;
                            q = q.nextZ;
                            qSize--;
                        }

                        if (tail != null) tail.nextZ = e;
                        else list = e;

                        e.prevZ = tail;
                        tail = e;
                    }

                    p = q;
                }

                tail!.nextZ = null;

                if (numMerges <= 1) return list;

                inSize *= 2;
            }
        }

        // z-order of a Vertex given coords and size of the data bounding box
        int ZOrder(double x_, double y_)
        {
            // coords are transformed into non-negative 15-bit integer range
            int x = (int)(32767.0 * (x_ - minX) * inv_size);
            int y = (int)(32767.0 * (y_ - minY) * inv_size);

            x = (x | (x << 8)) & 0x00FF00FF;
            x = (x | (x << 4)) & 0x0F0F0F0F;
            x = (x | (x << 2)) & 0x33333333;
            x = (x | (x << 1)) & 0x55555555;

            y = (y | (y << 8)) & 0x00FF00FF;
            y = (y | (y << 4)) & 0x0F0F0F0F;
            y = (y | (y << 2)) & 0x33333333;
            y = (y | (y << 1)) & 0x55555555;

            return x | (y << 1);
        }

        // find the leftmost node of a polygon ring
        Node GetLeftmost(Node start)
        {
            Node p = start;
            Node leftmost = start;
            do
            {
                if (p.x < leftmost.x || (p.x == leftmost.x && p.y < leftmost.y))
                    leftmost = p;
                p = p.next!;
            } while (p != start);

            return leftmost;
        }

        // check if a point lies within a convex triangle
        static bool PointInTriangle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            return (cx - px) * (ay - py) - (ax - px) * (cy - py) >= 0 &&
                   (ax - px) * (by - py) - (bx - px) * (ay - py) >= 0 &&
                   (bx - px) * (cy - py) - (cx - px) * (by - py) >= 0;
        }

        // check if a diagonal between two polygon nodes is valid (lies in polygon interior)
        bool IsValidDiagonal(Node a, Node b)
        {
            return a.next!.i != b.i && a.prev!.i != b.i && !IntersectsPolygon(a, b) && // dones't intersect other edges
                   ((LocallyInside(a, b) && LocallyInside(b, a) && MiddleInside(a, b) && // locally visible
                    (Area(a.prev, a, b.prev!) != 0.0 || Area(a, b.prev!, b) != 0.0)) || // does not create opposite-facing sectors
                    (Equals(a, b) && Area(a.prev, a, a.next) > 0 && Area(b.prev!, b, b.next!) > 0)); // special zero-length case
        }

        // signed area of a triangle
        static double Area(Node p, Node q, Node r)
        {
            return (q.y - p.y) * (r.x - q.x) - (q.x - p.x) * (r.y - q.y);
        }

        // check if two points are equal
        static bool Equals(Node p1, Node p2)
        {
            return p1.x == p2.x && p1.y == p2.y;
        }

        // check if two segments intersect
        static bool Intersects(Node p1, Node q1, Node p2, Node q2)
        {
            int o1 = Sign(Area(p1, q1, p2));
            int o2 = Sign(Area(p1, q1, q2));
            int o3 = Sign(Area(p2, q2, p1));
            int o4 = Sign(Area(p2, q2, q1));

            if (o1 != o2 && o3 != o4) return true; // general case

            if (o1 == 0 && OnSegment(p1, p2, q1)) return true; // p1, q1 and p2 are collinear and p2 lies on p1q1
            if (o2 == 0 && OnSegment(p1, q2, q1)) return true; // p1, q1 and q2 are collinear and q2 lies on p1q1
            if (o3 == 0 && OnSegment(p2, p1, q2)) return true; // p2, q2 and p1 are collinear and p1 lies on p2q2
            if (o4 == 0 && OnSegment(p2, q1, q2)) return true; // p2, q2 and q1 are collinear and q1 lies on p2q2

            return false;
        }

        // for collinear points p, q, r, check if point q lies on segment pr
        static bool OnSegment(Node p, Node q, Node r)
        {
            return q.x <= Math.Max(p.x, r.x) &&
                q.x >= Math.Min(p.x, r.x) &&
                q.y <= Math.Max(p.y, r.y) &&
                q.y >= Math.Min(p.y, r.y);
        }

        static int Sign(double val)
        {
            return (0.0 < val ? 1 : 0) - (val < 0.0 ? 1 : 0);
        }

        // check if a polygon diagonal intersects any polygon segments
        static bool IntersectsPolygon(Node a, Node b)
        {
            Node p = a;
            do
            {
                if (p.i != a.i && p.next!.i != a.i && p.i != b.i && p.next.i != b.i &&
                        Intersects(p, p.next, a, b)) return true;
                p = p.next!;
            } while (p != a);

            return false;
        }

        // check if a polygon diagonal is locally inside the polygon
        static bool LocallyInside(Node a, Node b)
        {
            return Area(a.prev!, a, a.next!) < 0 ?
                Area(a, b, a.next!) >= 0 && Area(a, a.prev!, b) >= 0 :
                Area(a, b, a.prev!) < 0 || Area(a, a.next!, b) < 0;
        }

        // check if the middle Vertex of a polygon diagonal is inside the polygon
        static bool MiddleInside(Node a, Node b)
        {
            Node p = a;
            bool inside = false;
            double px = (a.x + b.x) / 2;
            double py = (a.y + b.y) / 2;
            do
            {
                if (((p.y > py) != (p.next!.y > py)) && p.next.y != p.y &&
                        (px < (p.next.x - p.x) * (py - p.y) / (p.next.y - p.y) + p.x))
                    inside = !inside;
                p = p.next;
            } while (p != a);

            return inside;
        }

        // link two polygon vertices with a bridge; if the vertices belong to the same ring, it splits
        // polygon into two; if one belongs to the outer ring and another to a hole, it merges it into a
        // single ring
        static Node SplitPolygon(Node a, Node b)
        {
            Node a2 = new Node(a.i, a.x, a.y);
            Node b2 = new Node(b.i, b.x, b.y);
            Node an = a.next!;
            Node bp = b.prev!;

            a.next = b;
            b.prev = a;

            a2.next = an;
            an.prev = a2;

            b2.next = a2;
            a2.prev = b2;

            bp.next = b2;
            b2.prev = bp;

            return b2;
        }

        // create a node and optionally link it with previous one (in a circular doubly linked list)
        static Node InsertNode(int i, EarcutPoint pt, Node? last)
        {
            Node p = new Node((uint)i, pt.x, pt.y);

            if (last == null)
            {
                p.prev = p;
                p.next = p;
            }
            else
            {
                p.next = last.next;
                p.prev = last;
                last.next!.prev = p;
                last.next = p;
            }
            return p;
        }

        static void RemoveNode(Node p)
        {
            p.next!.prev = p.prev;
            p.prev!.next = p.next;

            if (p.prevZ != null) p.prevZ.nextZ = p.nextZ;
            if (p.nextZ != null) p.nextZ.prevZ = p.prevZ;
        }
    }
}
