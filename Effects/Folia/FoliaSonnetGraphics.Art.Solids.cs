namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSonnetSolidCuboid(Shape target, double x, double y, double width, double height,
        double depthX, double depthY, int color, double alpha)
    {
        double left = x - width / 2, right = x + width / 2;
        double top = y - height / 2, bottom = y + height / 2;
        FillPolygon(target, [[left, top], [left + depthX, top + depthY], [right + depthX, top + depthY], [right, top]],
            color, alpha * .42);
        FillPolygon(target, [[right, top], [right + depthX, top + depthY], [right + depthX, bottom + depthY], [right, bottom]],
            color, alpha * .68);
        FillPolygon(target, [[left, top], [right, top], [right, bottom], [left, bottom]], color, alpha * .24);
    }

    private static void DrawSonnetTriangularPrism(Shape target, double x, double y, double width, double height,
        double depthX, double depthY, int color, double alpha)
        => DrawExtrudedPolygon(target, [[x, y - height / 2], [x + width / 2, y + height / 2], [x - width / 2, y + height / 2]],
            depthX, depthY, color, alpha);

    private static void DrawSonnetHexagonalPrism(Shape target, double x, double y, double width, double height,
        double depthX, double depthY, int color, double alpha)
        => DrawExtrudedPolygon(target,
            [[x - width * .25, y - height / 2], [x + width * .25, y - height / 2], [x + width / 2, y],
                [x + width * .25, y + height / 2], [x - width * .25, y + height / 2], [x - width / 2, y]],
            depthX, depthY, color, alpha);

    private static void DrawSonnetTrapezoidPrism(Shape target, double x, double y, double topWidth, double bottomWidth, double height,
        double depthX, double depthY, int color, double alpha)
        => DrawExtrudedPolygon(target,
            [[x - topWidth / 2, y - height / 2], [x + topWidth / 2, y - height / 2],
                [x + bottomWidth / 2, y + height / 2], [x - bottomWidth / 2, y + height / 2]],
            depthX, depthY, color, alpha);

    private static void DrawExtrudedPolygon(Shape target, double[][] front, double dx, double dy, int color, double alpha)
    {
        var back = new double[front.Length][];
        for (int i = 0; i < front.Length; i++)
            back[i] = [front[i][0] + dx, front[i][1] + dy];
        for (int i = 0; i < front.Length; i++)
        {
            int next = (i + 1) % front.Length;
            FillPolygon(target, [front[i], back[i], back[next], front[next]], color, alpha * (.34 + i % 3 * .12));
        }
        FillPolygon(target, front, color, alpha * .22);
    }
}
