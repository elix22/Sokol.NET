// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/mesh_loader.h + mesh_loader.cpp (Box3D samples).
//
// The C++ loads Wavefront obj files with tiny_obj_loader (triangulate = true, mapbox earcut for polygons
// with more than four corners). This file carries a small obj reader that reproduces what tiny_obj_loader
// hands to the mesh loader for the sample files: the 'v' positions (parsed with tinyobj's own number
// parser, so the floats match bit for bit) and the 'f' polygons in file order, split exactly like tinyobj
// does it (shortest diagonal for quads, earcut after a Newell projection for larger polygons). Texture
// coordinates, normals, materials and groups are ignored, the mesh loader does not use them.


namespace Box3DSamples;

public sealed class TempMesh
{
    public readonly List<b3Vec3> vertices = new List<b3Vec3>();
    public readonly List<int> indices = new List<int>();
    public readonly List<byte> materialIndices = new List<byte>();
}

public static unsafe class MeshLoaderLib
{
    // tinyobj output that the mesh loader reads: attrib.vertices (xyz floats) and, per triangulated face,
    // num_face_vertices (always 3 here) and the vertex indices.
    private sealed class ObjData
    {
        public readonly List<float> vertices = new List<float>();
        public readonly List<int> faceVertexCounts = new List<int>();
        public readonly List<int> faceIndices = new List<int>();
    }

    // A missing obj is refused rather than fatal, so the samples still run from a
    // directory with no data beside them.
    private static ObjData? ParseObjFile( string path )
    {
        string text;
        try
        {
            text = AssetFiles.ReadAllText( path );
        }
        catch ( Exception e )
        {
            SLog.Error( $"Failed to load mesh '{path}': {e.Message}", "box3d" );
            return null;
        }

        return ParseObjText( text, path );
    }

    private static ObjData? ParseObjText( string text, string path )
    {
        ObjData data = new ObjData();
        List<int> polygon = new List<int>( 32 );

        int lineNumber = 0;
        int position = 0;
        while ( position < text.Length )
        {
            int lineEnd = text.IndexOf( '\n', position );
            if ( lineEnd < 0 )
            {
                lineEnd = text.Length;
            }

            ReadOnlySpan<char> line = text.AsSpan( position, lineEnd - position );
            position = lineEnd + 1;
            lineNumber += 1;

            // Skip leading space
            int start = 0;
            while ( start < line.Length && ( line[start] == ' ' || line[start] == '\t' ) )
            {
                start += 1;
            }

            line = line.Slice( start );
            if ( line.Length < 2 )
            {
                continue;
            }

            bool isSpace1 = line[1] == ' ' || line[1] == '\t';

            if ( line[0] == 'v' && isSpace1 )
            {
                ReadOnlySpan<char> token = line.Slice( 2 );
                float x = ParseReal( ref token, 0.0 );
                float y = ParseReal( ref token, 0.0 );
                float z = ParseReal( ref token, 0.0 );
                data.vertices.Add( x );
                data.vertices.Add( y );
                data.vertices.Add( z );
                continue;
            }

            if ( line[0] == 'f' && isSpace1 )
            {
                polygon.Clear();
                int vertexCount = data.vertices.Count / 3;
                ReadOnlySpan<char> token = line.Slice( 2 );
                token = SkipSpace( token );
                while ( token.Length > 0 && token[0] != '\r' && token[0] != '\n' )
                {
                    int end = 0;
                    while ( end < token.Length && token[end] != ' ' && token[end] != '\t' && token[end] != '\r' )
                    {
                        end += 1;
                    }

                    if ( FixIndex( Atoi( token.Slice( 0, end ) ), vertexCount, out int vertexIndex ) == false )
                    {
                        SLog.Error( $"Failed to load mesh '{path}': bad face index at line {lineNumber}", "box3d" );
                        return null;
                    }

                    polygon.Add( vertexIndex );
                    token = token.Slice( end );
                    while ( token.Length > 0 && ( token[0] == ' ' || token[0] == '\t' || token[0] == '\r' ) )
                    {
                        token = token.Slice( 1 );
                    }
                }

                TriangulateFace( data, polygon );
            }
        }

        return data;
    }

    private static ReadOnlySpan<char> SkipSpace( ReadOnlySpan<char> token )
    {
        int i = 0;
        while ( i < token.Length && ( token[i] == ' ' || token[i] == '\t' ) )
        {
            i += 1;
        }

        return token.Slice( i );
    }

    // C atoi: leading space, optional sign, digits, stops at the first other character ('/' of v/vt/vn)
    private static int Atoi( ReadOnlySpan<char> s )
    {
        int i = 0;
        while ( i < s.Length && ( s[i] == ' ' || s[i] == '\t' ) )
        {
            i += 1;
        }

        int sign = 1;
        if ( i < s.Length && ( s[i] == '+' || s[i] == '-' ) )
        {
            sign = s[i] == '-' ? -1 : 1;
            i += 1;
        }

        int value = 0;
        while ( i < s.Length && s[i] >= '0' && s[i] <= '9' )
        {
            value = unchecked( value * 10 + ( s[i] - '0' ) );
            i += 1;
        }

        return sign * value;
    }

    // tinyobj fixIndex for vertex indices (zero is not allowed)
    private static bool FixIndex( int idx, int n, out int ret )
    {
        if ( idx > 0 )
        {
            ret = idx - 1;
            return true;
        }

        if ( idx == 0 )
        {
            ret = idx - 1;
            return false;
        }

        // negative value = relative
        ret = n + idx;
        return ret >= 0;
    }

    // tinyobj parseReal: the token runs to the next space, tab or carriage return
    private static float ParseReal( ref ReadOnlySpan<char> token, double defaultValue )
    {
        token = SkipSpace( token );
        int end = 0;
        while ( end < token.Length && token[end] != ' ' && token[end] != '\t' && token[end] != '\r' )
        {
            end += 1;
        }

        double value = defaultValue;
        TryParseDouble( token.Slice( 0, end ), ref value );
        token = token.Slice( end );
        return (float)value;
    }

    // tinyobj tryParseDouble, kept operation by operation: it is not a correctly rounded parser and the
    // vertex positions must match the native loader.
    private static bool TryParseDouble( ReadOnlySpan<char> s, ref double result )
    {
        if ( s.Length == 0 )
        {
            return false;
        }

        double mantissa = 0.0;
        int exponent = 0;
        char sign = '+';
        char expSign = '+';
        int curr = 0;
        int read = 0;
        bool endNotReached;
        bool leadingDecimalDots = false;

        if ( s[curr] == '+' || s[curr] == '-' )
        {
            sign = s[curr];
            curr++;
            if ( curr != s.Length && s[curr] == '.' )
            {
                leadingDecimalDots = true;
            }
        }
        else if ( IsDigit( s[curr] ) )
        {
        }
        else if ( s[curr] == '.' )
        {
            leadingDecimalDots = true;
        }
        else
        {
            return false;
        }

        // Read the integer part.
        endNotReached = curr != s.Length;
        if ( leadingDecimalDots == false )
        {
            while ( endNotReached && IsDigit( s[curr] ) )
            {
                mantissa *= 10;
                mantissa += (int)( s[curr] - '0' );
                curr++;
                read++;
                endNotReached = curr != s.Length;
            }

            // We must make sure we actually got something.
            if ( read == 0 )
            {
                return false;
            }
        }

        if ( endNotReached )
        {
            bool assemble = false;

            // Read the decimal part.
            if ( s[curr] == '.' )
            {
                curr++;
                read = 1;
                endNotReached = curr != s.Length;
                while ( endNotReached && IsDigit( s[curr] ) )
                {
                    double scale = read < s_powLut.Length ? s_powLut[read] : Math.Pow( 10.0, -read );
                    mantissa += (int)( s[curr] - '0' ) * scale;
                    read++;
                    curr++;
                    endNotReached = curr != s.Length;
                }
            }
            else if ( s[curr] == 'e' || s[curr] == 'E' )
            {
            }
            else
            {
                assemble = true;
            }

            if ( assemble == false && endNotReached )
            {
                // Read the exponent part.
                if ( s[curr] == 'e' || s[curr] == 'E' )
                {
                    curr++;
                    endNotReached = curr != s.Length;
                    if ( endNotReached && ( s[curr] == '+' || s[curr] == '-' ) )
                    {
                        expSign = s[curr];
                        curr++;
                    }
                    else if ( endNotReached && IsDigit( s[curr] ) )
                    {
                    }
                    else
                    {
                        // Empty E is not allowed.
                        return false;
                    }

                    read = 0;
                    endNotReached = curr != s.Length;
                    while ( endNotReached && IsDigit( s[curr] ) )
                    {
                        if ( exponent > ( 2147483647 / 10 ) )
                        {
                            // Integer overflow
                            return false;
                        }

                        exponent *= 10;
                        exponent += (int)( s[curr] - '0' );
                        curr++;
                        read++;
                        endNotReached = curr != s.Length;
                    }

                    exponent *= ( expSign == '+' ? 1 : -1 );
                    if ( read == 0 )
                    {
                        return false;
                    }
                }
            }
        }

        result = ( sign == '+' ? 1 : -1 ) * ( exponent != 0 ? Math.ScaleB( mantissa * Math.Pow( 5.0, exponent ), exponent ) : mantissa );
        return true;
    }

    private static readonly double[] s_powLut = { 1.0, 0.1, 0.01, 0.001, 0.0001, 0.00001, 0.000001, 0.0000001 };

    private static bool IsDigit( char c ) => c >= '0' && c <= '9';

    // tinyobj exportGroupsToShape with triangulate = true and TINYOBJLOADER_USE_MAPBOX_EARCUT
    private static void TriangulateFace( ObjData data, List<int> face )
    {
        List<float> v = data.vertices;
        int npolys = face.Count;

        if ( npolys < 3 )
        {
            // Face must have 3+ vertices.
            return;
        }

        if ( npolys == 3 )
        {
            data.faceIndices.Add( face[0] );
            data.faceIndices.Add( face[1] );
            data.faceIndices.Add( face[2] );
            data.faceVertexCounts.Add( 3 );
            return;
        }

        if ( npolys == 4 )
        {
            int vi0 = face[0];
            int vi1 = face[1];
            int vi2 = face[2];
            int vi3 = face[3];

            if ( ( 3 * vi0 + 2 ) >= v.Count || ( 3 * vi1 + 2 ) >= v.Count || ( 3 * vi2 + 2 ) >= v.Count ||
                 ( 3 * vi3 + 2 ) >= v.Count )
            {
                // Invalid triangle.
                return;
            }

            float v0x = v[vi0 * 3 + 0];
            float v0y = v[vi0 * 3 + 1];
            float v0z = v[vi0 * 3 + 2];
            float v1x = v[vi1 * 3 + 0];
            float v1y = v[vi1 * 3 + 1];
            float v1z = v[vi1 * 3 + 2];
            float v2x = v[vi2 * 3 + 0];
            float v2y = v[vi2 * 3 + 1];
            float v2z = v[vi2 * 3 + 2];
            float v3x = v[vi3 * 3 + 0];
            float v3y = v[vi3 * 3 + 1];
            float v3z = v[vi3 * 3 + 2];

            // There are two candidates to split the quad into two triangles. Choose the shortest edge.
            float e02x = v2x - v0x;
            float e02y = v2y - v0y;
            float e02z = v2z - v0z;
            float e13x = v3x - v1x;
            float e13y = v3y - v1y;
            float e13z = v3z - v1z;

            float sqr02 = e02x * e02x + e02y * e02y + e02z * e02z;
            float sqr13 = e13x * e13x + e13y * e13y + e13z * e13z;

            if ( sqr02 < sqr13 )
            {
                // [0, 1, 2], [0, 2, 3]
                data.faceIndices.Add( vi0 );
                data.faceIndices.Add( vi1 );
                data.faceIndices.Add( vi2 );
                data.faceIndices.Add( vi0 );
                data.faceIndices.Add( vi2 );
                data.faceIndices.Add( vi3 );
            }
            else
            {
                // [0, 1, 3], [1, 2, 3]
                data.faceIndices.Add( vi0 );
                data.faceIndices.Add( vi1 );
                data.faceIndices.Add( vi3 );
                data.faceIndices.Add( vi1 );
                data.faceIndices.Add( vi2 );
                data.faceIndices.Add( vi3 );
            }

            data.faceVertexCounts.Add( 3 );
            data.faceVertexCounts.Add( 3 );
            return;
        }

        // Find the normal axis of the polygon using Newell's method
        float nx = 0.0f, ny = 0.0f, nz = 0.0f;
        for ( int k = 0; k < npolys; ++k )
        {
            int vi0 = face[k % npolys];
            int vi0_2 = face[( k + 1 ) % npolys];

            float p1x = v[vi0 * 3 + 0], p1y = v[vi0 * 3 + 1], p1z = v[vi0 * 3 + 2];
            float p2x = v[vi0_2 * 3 + 0], p2y = v[vi0_2 * 3 + 1], p2z = v[vi0_2 * 3 + 2];

            float ax = p1x - p2x, ay = p1y - p2y, az = p1z - p2z;
            float bx = p1x + p2x, by = p1y + p2y, bz = p1z + p2z;

            nx += ( ay * bz );
            ny += ( az * bx );
            nz += ( ax * by );
        }

        float lengthN = MathF.Sqrt( nx * nx + ny * ny + nz * nz );

        // Check if zero length normal
        if ( lengthN <= 0 )
        {
            return;
        }

        // Negative is to flip the normal to the correct direction
        float invLength = -1.0f / lengthN;
        nx *= invLength;
        ny *= invLength;
        nz *= invLength;

        float wx = nx, wy = ny, wz = nz;
        float rx, ry, rz;
        if ( MathF.Abs( wx ) > 0.9999999f )
        {
            rx = 0.0f;
            ry = 1.0f;
            rz = 0.0f;
        }
        else
        {
            rx = 1.0f;
            ry = 0.0f;
            rz = 0.0f;
        }

        // axis_v = Normalize( cross( axis_w, a ) )
        float cvx = wy * rz - wz * ry;
        float cvy = wz * rx - wx * rz;
        float cvz = wx * ry - wy * rx;
        float invV = 1.0f / MathF.Sqrt( cvx * cvx + cvy * cvy + cvz * cvz );
        float vx = cvx * invV, vy = cvy * invV, vz = cvz * invV;

        // axis_u = cross( axis_w, axis_v )
        float ux = wy * vz - wz * vy;
        float uy = wz * vx - wx * vz;
        float uz = wx * vy - wy * vx;

        // Project to the polygon plane: WorldToLocal keeps dot(a, u) and dot(a, v)
        double[] xs = new double[npolys];
        double[] ys = new double[npolys];
        for ( int k = 0; k < npolys; k++ )
        {
            int vi0 = face[k];
            float px = v[vi0 * 3 + 0], py = v[vi0 * 3 + 1], pz = v[vi0 * 3 + 2];
            float lx = px * ux + py * uy + pz * uz;
            float ly = px * vx + py * vy + pz * vz;
            xs[k] = lx;
            ys[k] = ly;
        }

        List<int> earIndices = Earcut.Triangulate( xs, ys );

        for ( int k = 0; k < earIndices.Count / 3; k++ )
        {
            data.faceIndices.Add( face[earIndices[3 * k + 0]] );
            data.faceIndices.Add( face[earIndices[3 * k + 1]] );
            data.faceIndices.Add( face[earIndices[3 * k + 2]] );
            data.faceVertexCounts.Add( 3 );
        }
    }

    // Port of mapbox earcut (samples/earcut.h) for a single ring without holes. tinyobj never passes holes
    // and the z-order hashing only starts above 80 points; the sample polygons have at most 16.
    private sealed class Earcut
    {
        private sealed class Node
        {
            public readonly int i;
            public readonly double x;
            public readonly double y;
            public Node prev = null!;
            public Node next = null!;

            public Node( int index, double x_, double y_ )
            {
                i = index;
                x = x_;
                y = y_;
            }
        }

        private readonly List<int> indices = new List<int>();
        private int vertices;

        public static List<int> Triangulate( double[] xs, double[] ys )
        {
            Earcut earcut = new Earcut();
            earcut.Run( xs, ys );
            return earcut.indices;
        }

        private void Run( double[] xs, double[] ys )
        {
            indices.Clear();
            vertices = 0;

            if ( xs.Length == 0 )
            {
                return;
            }

            B3_ASSERT( xs.Length <= 80 );

            Node? outerNode = LinkedList( xs, ys, true );
            if ( outerNode == null || outerNode.prev == outerNode.next )
            {
                return;
            }

            EarcutLinked( outerNode, 0 );
        }

        // create a circular doubly linked list from polygon points in the specified winding order
        private Node? LinkedList( double[] xs, double[] ys, bool clockwise )
        {
            double sum = 0;
            int len = xs.Length;
            int i, j;
            Node? last = null;

            // calculate original winding order of a polygon ring
            for ( i = 0, j = len > 0 ? len - 1 : 0; i < len; j = i++ )
            {
                double p20 = xs[j];
                double p10 = xs[i];
                double p11 = ys[i];
                double p21 = ys[j];
                sum += ( p20 - p10 ) * ( p11 + p21 );
            }

            // link points into circular doubly-linked list in the specified winding order
            if ( clockwise == ( sum > 0 ) )
            {
                for ( i = 0; i < len; i++ )
                {
                    last = InsertNode( vertices + i, xs[i], ys[i], last );
                }
            }
            else
            {
                for ( i = len; i-- > 0; )
                {
                    last = InsertNode( vertices + i, xs[i], ys[i], last );
                }
            }

            if ( last != null && EqualsNode( last, last.next ) )
            {
                RemoveNode( last );
                last = last.next;
            }

            vertices += len;

            return last;
        }

        // eliminate colinear or duplicate points
        private Node FilterPoints( Node start, Node? end = null )
        {
            if ( end == null )
            {
                end = start;
            }

            Node p = start;
            bool again;
            do
            {
                again = false;

                // C: !p->steiner && ... (steiner points only come from holes, which tinyobj never passes)
                if ( EqualsNode( p, p.next ) || Area( p.prev, p, p.next ) == 0 )
                {
                    RemoveNode( p );
                    p = end = p.prev;

                    if ( p == p.next )
                    {
                        break;
                    }

                    again = true;
                }
                else
                {
                    p = p.next;
                }
            }
            while ( again || p != end );

            return end;
        }

        // main ear slicing loop which triangulates a polygon (given as a linked list)
        private void EarcutLinked( Node? ear, int pass )
        {
            if ( ear == null )
            {
                return;
            }

            Node stop = ear;
            Node prev;
            Node next;

            // iterate through ears, slicing them one by one
            while ( ear.prev != ear.next )
            {
                prev = ear.prev;
                next = ear.next;

                if ( IsEar( ear ) )
                {
                    // cut off the triangle
                    indices.Add( prev.i );
                    indices.Add( ear.i );
                    indices.Add( next.i );

                    RemoveNode( ear );

                    // skipping the next vertice leads to less sliver triangles
                    ear = next.next;
                    stop = next.next;

                    continue;
                }

                ear = next;

                // if we looped through the whole remaining polygon and can't find any more ears
                if ( ear == stop )
                {
                    // try filtering points and slicing again
                    if ( pass == 0 )
                    {
                        EarcutLinked( FilterPoints( ear ), 1 );
                    }
                    // if this didn't work, try curing all small self-intersections locally
                    else if ( pass == 1 )
                    {
                        ear = CureLocalIntersections( FilterPoints( ear ) );
                        EarcutLinked( ear, 2 );
                    }
                    // as a last resort, try splitting the remaining polygon into two
                    else if ( pass == 2 )
                    {
                        SplitEarcut( ear );
                    }

                    break;
                }
            }
        }

        // check whether a polygon node forms a valid ear with adjacent nodes
        private bool IsEar( Node ear )
        {
            Node a = ear.prev;
            Node b = ear;
            Node c = ear.next;

            if ( Area( a, b, c ) >= 0 )
            {
                return false; // reflex, can't be an ear
            }

            // now make sure we don't have other points inside the potential ear
            Node p = ear.next.next;

            while ( p != ear.prev )
            {
                if ( PointInTriangle( a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y ) && Area( p.prev, p, p.next ) >= 0 )
                {
                    return false;
                }

                p = p.next;
            }

            return true;
        }

        // go through all polygon nodes and cure small local self-intersections
        private Node CureLocalIntersections( Node start )
        {
            Node p = start;
            do
            {
                Node a = p.prev;
                Node b = p.next.next;

                // a self-intersection where edge (v[i-1],v[i]) intersects (v[i+1],v[i+2])
                if ( EqualsNode( a, b ) == false && Intersects( a, p, p.next, b ) && LocallyInside( a, b ) && LocallyInside( b, a ) )
                {
                    indices.Add( a.i );
                    indices.Add( p.i );
                    indices.Add( b.i );

                    // remove two nodes involved
                    RemoveNode( p );
                    RemoveNode( p.next );

                    p = start = b;
                }

                p = p.next;
            }
            while ( p != start );

            return FilterPoints( p );
        }

        // try splitting polygon into two and triangulate them independently
        private void SplitEarcut( Node start )
        {
            // look for a valid diagonal that divides the polygon into two
            Node a = start;
            do
            {
                Node b = a.next.next;
                while ( b != a.prev )
                {
                    if ( a.i != b.i && IsValidDiagonal( a, b ) )
                    {
                        // split the polygon in two by the diagonal
                        Node c = SplitPolygon( a, b );

                        // filter colinear points around the cuts
                        a = FilterPoints( a, a.next );
                        c = FilterPoints( c, c.next );

                        // run earcut on each half
                        EarcutLinked( a, 0 );
                        EarcutLinked( c, 0 );
                        return;
                    }

                    b = b.next;
                }

                a = a.next;
            }
            while ( a != start );
        }

        // check if a point lies within a convex triangle
        private static bool PointInTriangle( double ax, double ay, double bx, double by, double cx, double cy, double px, double py )
        {
            return ( cx - px ) * ( ay - py ) - ( ax - px ) * ( cy - py ) >= 0 && ( ax - px ) * ( by - py ) - ( bx - px ) * ( ay - py ) >= 0 &&
                   ( bx - px ) * ( cy - py ) - ( cx - px ) * ( by - py ) >= 0;
        }

        // check if a diagonal between two polygon nodes is valid (lies in polygon interior)
        private bool IsValidDiagonal( Node a, Node b )
        {
            return a.next.i != b.i && a.prev.i != b.i && IntersectsPolygon( a, b ) == false && // dones't intersect other edges
                   ( ( LocallyInside( a, b ) && LocallyInside( b, a ) && MiddleInside( a, b ) && // locally visible
                       ( Area( a.prev, a, b.prev ) != 0.0 || Area( a, b.prev, b ) != 0.0 ) ) || // does not create opposite-facing sectors
                     ( EqualsNode( a, b ) && Area( a.prev, a, a.next ) > 0 && Area( b.prev, b, b.next ) > 0 ) ); // special zero-length case
        }

        // signed area of a triangle
        private static double Area( Node p, Node q, Node r )
        {
            return ( q.y - p.y ) * ( r.x - q.x ) - ( q.x - p.x ) * ( r.y - q.y );
        }

        // check if two points are equal
        private static bool EqualsNode( Node p1, Node p2 )
        {
            return p1.x == p2.x && p1.y == p2.y;
        }

        // check if two segments intersect
        private static bool Intersects( Node p1, Node q1, Node p2, Node q2 )
        {
            int o1 = Sign( Area( p1, q1, p2 ) );
            int o2 = Sign( Area( p1, q1, q2 ) );
            int o3 = Sign( Area( p2, q2, p1 ) );
            int o4 = Sign( Area( p2, q2, q1 ) );

            if ( o1 != o2 && o3 != o4 )
            {
                return true; // general case
            }

            if ( o1 == 0 && OnSegment( p1, p2, q1 ) )
            {
                return true; // p1, q1 and p2 are collinear and p2 lies on p1q1
            }

            if ( o2 == 0 && OnSegment( p1, q2, q1 ) )
            {
                return true; // p1, q1 and q2 are collinear and q2 lies on p1q1
            }

            if ( o3 == 0 && OnSegment( p2, p1, q2 ) )
            {
                return true; // p2, q2 and p1 are collinear and p1 lies on p2q2
            }

            if ( o4 == 0 && OnSegment( p2, q1, q2 ) )
            {
                return true; // p2, q2 and q1 are collinear and q1 lies on p2q2
            }

            return false;
        }

        // for collinear points p, q, r, check if point q lies on segment pr
        private static bool OnSegment( Node p, Node q, Node r )
        {
            return q.x <= Math.Max( p.x, r.x ) && q.x >= Math.Min( p.x, r.x ) && q.y <= Math.Max( p.y, r.y ) && q.y >= Math.Min( p.y, r.y );
        }

        private static int Sign( double val )
        {
            return ( 0.0 < val ? 1 : 0 ) - ( val < 0.0 ? 1 : 0 );
        }

        // check if a polygon diagonal intersects any polygon segments
        private static bool IntersectsPolygon( Node a, Node b )
        {
            Node p = a;
            do
            {
                if ( p.i != a.i && p.next.i != a.i && p.i != b.i && p.next.i != b.i && Intersects( p, p.next, a, b ) )
                {
                    return true;
                }

                p = p.next;
            }
            while ( p != a );

            return false;
        }

        // check if a polygon diagonal is locally inside the polygon
        private static bool LocallyInside( Node a, Node b )
        {
            return Area( a.prev, a, a.next ) < 0 ? Area( a, b, a.next ) >= 0 && Area( a, a.prev, b ) >= 0
                                                 : Area( a, b, a.prev ) < 0 || Area( a, a.next, b ) < 0;
        }

        // check if the middle Vertex of a polygon diagonal is inside the polygon
        private static bool MiddleInside( Node a, Node b )
        {
            Node p = a;
            bool inside = false;
            double px = ( a.x + b.x ) / 2;
            double py = ( a.y + b.y ) / 2;
            do
            {
                if ( ( ( p.y > py ) != ( p.next.y > py ) ) && p.next.y != p.y &&
                     ( px < ( p.next.x - p.x ) * ( py - p.y ) / ( p.next.y - p.y ) + p.x ) )
                {
                    inside = !inside;
                }

                p = p.next;
            }
            while ( p != a );

            return inside;
        }

        // link two polygon vertices with a bridge; the vertices belong to the same ring, so it splits
        // the polygon into two
        private static Node SplitPolygon( Node a, Node b )
        {
            Node a2 = new Node( a.i, a.x, a.y );
            Node b2 = new Node( b.i, b.x, b.y );
            Node an = a.next;
            Node bp = b.prev;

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
        private static Node InsertNode( int i, double x, double y, Node? last )
        {
            Node p = new Node( i, x, y );

            if ( last == null )
            {
                p.prev = p;
                p.next = p;
            }
            else
            {
                p.next = last.next;
                p.prev = last;
                last.next.prev = p;
                last.next = p;
            }

            return p;
        }

        private static void RemoveNode( Node p )
        {
            p.next.prev = p.prev;
            p.prev.next = p.next;
        }
    }

    private static void BuildTempMesh( ObjData data, TempMesh mesh, float scale, bool zUp )
    {
        List<float> v = data.vertices;
        int vertexCount = v.Count / 3;
        for ( int i = 0; i < vertexCount; i++ )
        {
            float x = scale * v[3 * i + 0];
            float y = scale * v[3 * i + 1];
            float z = scale * v[3 * i + 2];
            b3Vec3 vertex = zUp ? V3( y, z, x ) : V3( x, y, z );
            mesh.vertices.Add( vertex );
        }

        // The C++ loops over the tinyobj shapes; their faces are in file order, as they are here
        int materialIndex = 0;
        int faceCount = data.faceVertexCounts.Count;
        int baseIndex = 0;
        for ( int faceIndex = 0; faceIndex < faceCount; ++faceIndex )
        {
            int faceVertexCount = data.faceVertexCounts[faceIndex];

            // todo only triangles for now
            if ( faceVertexCount != 3 )
            {
                baseIndex += faceVertexCount;
                continue;
            }

            for ( int vertexIndex = 0; vertexIndex < faceVertexCount; ++vertexIndex )
            {
                mesh.indices.Add( data.faceIndices[baseIndex + vertexIndex] );
            }

            mesh.materialIndices.Add( (byte)materialIndex );
            materialIndex = ( materialIndex + 1 ) % 3;

            baseIndex += faceVertexCount;
        }
    }

    // Load a wavefront obj file using tiny obj loader and earcut for triangulation.
    public static bool LoadTempMesh( string path, TempMesh tempMesh, float scale, bool zUp )
    {
        tempMesh.vertices.Clear();
        tempMesh.indices.Clear();
        tempMesh.materialIndices.Clear();

        ObjData? data = ParseObjFile( path );
        if ( data == null )
        {
            return false;
        }

        BuildTempMesh( data, tempMesh, scale, zUp );
        return true;
    }

    // Returns null if the mesh cannot be created.
    public static b3MeshData* CreateMeshData( string path, float scale, bool zUp, bool useMedianSplit, bool identifyConvexEdges,
                                              bool weldVertices )
    {
        ObjData? data = ParseObjFile( path );
        if ( data == null )
        {
            return null;
        }

        return CreateMeshDataFromObj( data, path, scale, zUp, useMedianSplit, identifyConvexEdges, weldVertices );
    }

    // Same as CreateMeshData for obj text that is already in memory (for platforms that fetch files
    // asynchronously). The path is only used in messages.
    public static b3MeshData* CreateMeshDataFromText( string objText, string path, float scale, bool zUp, bool useMedianSplit,
                                                      bool identifyConvexEdges, bool weldVertices )
    {
        ObjData? data = ParseObjText( objText, path );
        if ( data == null )
        {
            return null;
        }

        return CreateMeshDataFromObj( data, path, scale, zUp, useMedianSplit, identifyConvexEdges, weldVertices );
    }

    private static b3MeshData* CreateMeshDataFromObj( ObjData data, string path, float scale, bool zUp, bool useMedianSplit,
                                                      bool identifyConvexEdges, bool weldVertices )
    {
        TempMesh mesh = new TempMesh();
        BuildTempMesh( data, mesh, scale, zUp );

        b3Vec3[] vertices = mesh.vertices.ToArray();
        int[] indices = mesh.indices.ToArray();
        byte[] materialIndices = mesh.materialIndices.ToArray();

        b3MeshData* meshData;
        fixed ( b3Vec3* pv = vertices )
        fixed ( int* pi = indices )
        fixed ( byte* pm = materialIndices )
        {
            b3MeshDef def = default;
            def.vertices = pv;
            def.vertexCount = vertices.Length;
            def.indices = pi;
            def.triangleCount = indices.Length / 3;
            def.materialIndices = pm;
            def.useMedianSplit = useMedianSplit;
            def.identifyEdges = identifyConvexEdges;
            def.weldVertices = weldVertices;
            def.weldTolerance = 0.002f;

            meshData = b3CreateMesh( in def, ref System.Runtime.CompilerServices.Unsafe.NullRef<int>(), 0 );
        }

        if ( meshData == null )
        {
            SLog.Error( $"Mesh '{path}' has no usable triangles", "box3d" );
        }

        return meshData;
    }

    // Null tolerant.
    public static void DestroyMeshData( b3MeshData* meshData )
    {
        if ( meshData != null )
        {
            b3DestroyMesh( meshData );
        }
    }
}
