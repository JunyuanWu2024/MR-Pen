using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class DrawingBoundaryChecker

{

    public static bool IsInsideDrawingArea(Vector3 position)

    {

        if (!PenCornerSetter.IsDrawingAreaSet || PenCornerSetter.DrawingCorners.Length < 4)

            return false;

        Vector2 p = new Vector2(position.x, position.z);

        Vector2[] corners = new Vector2[4];

        for (int i = 0; i < 4; i++)

            corners[i] = new Vector2(PenCornerSetter.DrawingCorners[i].x, PenCornerSetter.DrawingCorners[i].z);

        return IsPointInQuad(p, corners);

    }

    private static bool IsPointInQuad(Vector2 p, Vector2[] quad)

    {

        // 用叉乘判断 p 是否在四边形内（凸四边形）

        bool SameSide(Vector2 a, Vector2 b, Vector2 c, Vector2 d)

        {

            Vector2 ab = b - a;

            Vector2 ap = c - a;

            Vector2 aq = d - a;

            float cross1 = ab.x * ap.y - ab.y * ap.x;

            float cross2 = ab.x * aq.y - ab.y * aq.x;

            return cross1 * cross2 >= 0;

        }

        return SameSide(quad[0], quad[1], p, quad[2]) &&

               SameSide(quad[1], quad[2], p, quad[3]) &&

               SameSide(quad[2], quad[3], p, quad[0]) &&

               SameSide(quad[3], quad[0], p, quad[1]);

    }

}
