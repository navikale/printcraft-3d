namespace PrintCraft3D.StackableBins.Tests;

static class Overhang
{
    /// <summary>What hangs further than a printer can bridge, or null.</summary>
    public static string? Of(TriangleMesh mesh)
    {
        double wide = mesh.Vertices.Max(v => v.X), deep = mesh.Vertices.Max(v => v.Y), high = mesh.Vertices.Max(v => v.Z), step = Math.Max(.6, Math.Max(wide, Math.Max(deep, high)) / 170);
        int nx = (int)(wide / step) + 1, ny = (int)(deep / step) + 1, nz = (int)(high / step) + 1;
        var probe = new Probe(mesh);
        var solid = new bool[nx, ny, nz];
        for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
                foreach (var (from, to) in probe.Column((x + .5) * step + 1.3e-4, (y + .5) * step + .7e-4))
                    for (int z = Math.Max(0, (int)Math.Ceiling(from / step - .5)); z < nz && (z + .5) * step < to; z++) solid[x, y, z] = true;
        bool At(int x, int y, int z) => x >= 0 && y >= 0 && x < nx && y < ny && solid[x, y, z];
        const double bridge = 22, edge = 2.5;
        int most = (int)(bridge / step);
        // Below that is the first layer, which the printer presses on.
        for (int z = (int)(1 / step) + 1; z < nz; z++)
        {
            // Slopes of 45°, and one cell more for what the grid rounds
            bool Carried(int x, int y) { for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++) if (At(x + dx, y + dy, z - 1)) return true; return false; }
            for (int x = 0; x < nx; x++)
                for (int y = 0; y < ny; y++)
                {
                    if (!solid[x, y, z] || Carried(x, y)) continue;
                    // A bridge has something to rest on at both ends.
                    bool Ends(int dx, int dy)
                    {
                        int length = 0, near = (int)(edge / step);
                        // The next piece of an arc
                        foreach (int way in new[] { -1, 1 }) for (int k = 1; k <= near && At(x + way * k * dx, y + way * k * dy, z); k++) if (Carried(x + way * k * dx, y + way * k * dy)) return true;
                        foreach (int way in new[] { -1, 1 })
                        {
                            int k = 1;
                            while (At(x + way * k * dx, y + way * k * dy, z) && !Carried(x + way * k * dx, y + way * k * dy)) k++;
                            if (!At(x + way * k * dx, y + way * k * dy, z)) return false;
                            length += k;
                        }
                        return length <= most;
                    }
                    if (!Ends(1, 0) && !Ends(0, 1)) return $"nothing below ({(x + .5) * step:0.#}, {(y + .5) * step:0.#}, {(z + .5) * step:0.#}) of {wide:0} × {deep:0} × {high:0}";
                }
        }
        return null;
    }
}
