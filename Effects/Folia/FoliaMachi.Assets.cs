using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct MachiCamera(Matrix4x4 ViewProjection, Matrix4x4 View,
    Matrix4x4 Projection, Matrix4x4 RayBasis, float VerticalFieldOfView, float FocusDistance);

internal sealed partial class FoliaMachi
{
    private const uint SceneMagic = 0x3448434D;
    internal const byte CruiseWindowMaterial = 19;
    internal const int CruiseWindowIdBits = 9;
    private const int MaximumIndices = 600_000 * 3;
    private const float HalfFrameHeightMm = 12;
    private static readonly float DefaultHalfFov = MathF.Atan(HalfFrameHeightMm / AppSettings.MachiDefaultFocalLengthMm);
    private const float SubtitleReserve = .05f;
    private const float FramingLimit = .96f;
    private const float FullPortraitAspect = .62f;
    private const float MovingFramingBlend = .15f;
    private static readonly ConcurrentDictionary<string, WeakReference<FoliaMachi>> DecodedScenes = new(StringComparer.Ordinal);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly record struct PackedVertex(
        float X, float Y, float Z,
        short Nx, short Ny, short Nz, ushort U, ushort V,
        byte Material, byte Gain, byte R, byte G, byte B, byte Surface, ushort OverlayU, ushort OverlayV);

    private readonly record struct FramingPoint(Vector3 World, Vector3 Authored);

    private readonly Vector3 _fitCenter;
    private readonly Vector3 _lyricBoardMin, _lyricBoardMax;
    private readonly FramingPoint[] _framingPoints;
    private readonly float _azimuth, _elevation, _zoom;
    private readonly uint _trafficSeed;

    internal readonly record struct Actor(uint FirstIndex, uint IndexCount, uint Kind, Vector3 Pivot, Vector3 Axis);
    internal readonly record struct Light(Vector3 Position, Vector3 Direction, Vector3 Color, float Intensity, float Range,
        float CosInner, float CosOuter, uint Profile = 0, Vector2 Aperture = default);
    internal readonly record struct DynamicLight(int ActorIndex, Vector3 LocalPosition, Vector3 LocalDirection, Vector3 Color,
        float Intensity, float Range, float CosInner, float CosOuter, uint Profile, Vector2 Aperture = default);
    internal Actor[] Actors { get; } = [];
    internal Light[] Lights { get; }
    internal DynamicLight[] DynamicLights { get; } = [];
    internal int StaticIndexCount { get; }
    internal uint[] Indices { get; } = [];
    internal byte[] SignPixels { get; } = [];
    internal int SignWidth { get; }
    internal int SignHeight { get; }
    internal string SceneId { get; }
    internal WeatherLayout Weather { get; }
    internal SteamEmitter[] Steam { get; }

    private FoliaMachi(BinaryReader reader, CancellationToken cancellationToken, WeatherLayout weather, SteamEmitter[] steam,
        string sceneId)
    {
        SceneId = sceneId;
        // Keep the schedule stable across song changes and share it with the startup preview.
        _trafficSeed = Hash("car:", sceneId, "");
        Weather = weather;
        Steam = steam;
        if (reader.ReadUInt32() != SceneMagic)
            throw new InvalidDataException("Unsupported Machi scene format.");

        int vertexCount = ReadCount(reader, MaximumIndices);
        int indexCount = ReadCount(reader, MaximumIndices);
        if (indexCount % 3 != 0)
            throw new InvalidDataException("The Machi scene contains an incomplete triangle.");
        SignWidth = ReadCount(reader, 4096);
        SignHeight = ReadCount(reader, 4096);
        int points = ReadCount(reader, 128);
        _azimuth = reader.ReadSingle();
        _elevation = reader.ReadSingle();
        _zoom = reader.ReadSingle();
        _ = reader.ReadSingle(); // Legacy weather extent in the packed scene header.
        int actorCount = ReadCount(reader, 16, minimum: 0);
        StaticIndexCount = ReadCount(reader, indexCount);
        int lights = ReadCount(reader, 128, minimum: 0);

        Vector3 back = OrbitDirection(_azimuth, _elevation);
        Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        Vector3 up = Vector3.Cross(back, right);
        Vector3 minimum = new(float.PositiveInfinity);
        Vector3 maximum = new(float.NegativeInfinity);
        _framingPoints = new FramingPoint[points];
        for (int i = 0; i < points; i++)
        {
            var point = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var local = new Vector3(Vector3.Dot(point, right), Vector3.Dot(point, up), Vector3.Dot(point, back));
            _framingPoints[i] = new(point, local);
            minimum = Vector3.Min(minimum, local);
            maximum = Vector3.Max(maximum, local);
        }
        Vector3 center = (maximum + minimum) * .5f;
        _fitCenter = right * center.X + up * center.Y + back * center.Z;
        for (int i = 0; i < points; i++)
            _framingPoints[i] = _framingPoints[i] with { Authored = _framingPoints[i].Authored - center };

        bool isCruise = sceneId == "cruise";
        Actors = new Actor[actorCount + (isCruise ? CruiseBuoys.Count : 0)];
        uint nextIndex = (uint)StaticIndexCount;
        for (int i = 0; i < actorCount; i++)
        {
            uint kind = reader.ReadUInt32();
            uint first = reader.ReadUInt32();
            uint count = reader.ReadUInt32();
            if (kind is < 1 or > 7 || first != nextIndex || count == 0 || count % 3 != 0 || count > indexCount - (long)first)
                throw new InvalidDataException("Invalid Machi actor range.");
            var pivot = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var axis = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            Actors[i] = new(first, count, kind, pivot, axis);
            nextIndex += count;
        }
        if (nextIndex != indexCount || StaticIndexCount % 3 != 0)
            throw new InvalidDataException("Machi scene and actor ranges do not cover the triangle buffer.");
        Lights = new Light[lights];
        for (int i = 0; i < Lights.Length; i++)
        {
            var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var direction = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var color = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            Lights[i] = new Light(position, direction, color, reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        var (spectrumVertices, spectrumIndices) = SpectrumDisplay.SizeForScene(sceneId);
        Mesh = ReadVertices(reader.BaseStream, vertexCount, isCruise ? CruiseBuoys.VertexCount : spectrumVertices, sceneId, cancellationToken,
            out var boardMin, out var boardMax);
        _lyricBoardMin = float.IsFinite(boardMin.X) ? boardMin : _fitCenter;
        _lyricBoardMax = float.IsFinite(boardMax.X) ? boardMax : _fitCenter;
        Indices = new uint[indexCount + (isCruise ? CruiseBuoys.IndexCount : spectrumIndices)];
        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(Indices.AsSpan(0, indexCount)));
        foreach (uint index in Indices.AsSpan(0, indexCount))
            if (index >= vertexCount)
                throw new InvalidDataException("A Machi scene index refers outside the vertex buffer.");
        if (spectrumIndices != 0)
        {
            // Keep all scenery in the static BLAS and move only the packed actor ranges.
            Indices.AsSpan(StaticIndexCount, indexCount - StaticIndexCount).CopyTo(Indices.AsSpan(StaticIndexCount + spectrumIndices));
            SpectrumDisplay.Write(sceneId, Mesh.AsSpan(vertexCount), Indices.AsSpan(StaticIndexCount, spectrumIndices), (uint)vertexCount);
            for (int i = 0; i < Actors.Length; i++)
                Actors[i] = Actors[i] with { FirstIndex = Actors[i].FirstIndex + (uint)spectrumIndices };
            StaticIndexCount += spectrumIndices;
        }
        if (isCruise)
            CruiseBuoys.WriteMesh(Mesh.AsSpan(vertexCount), Indices.AsSpan(indexCount), Actors.AsSpan(actorCount),
                (uint)vertexCount, (uint)indexCount);
        cancellationToken.ThrowIfCancellationRequested();
        _boardFaces = BuildBoardFaces();
        SignPixels = new byte[checked(SignWidth * SignHeight * 4)];
        reader.BaseStream.ReadExactly(SignPixels);
        cancellationToken.ThrowIfCancellationRequested();
        if (!isCruise)
        {
            BuildVehicleHeadlights(sceneId, Lights, out var combinedLights, out var dynamicLights);
            Lights = combinedLights;
            DynamicLights = dynamicLights;
        }
    }

    internal static FoliaMachi Load(string sceneId, CancellationToken cancellationToken = default)
    {
        sceneId = sceneId is "station" or "kowloon" or "cruise" ? sceneId : "konbini";
        cancellationToken.ThrowIfCancellationRequested();
        if (DecodedScenes.TryGetValue(sceneId, out var cached) && cached.TryGetTarget(out var decoded))
            return decoded;
        using Stream stream = typeof(FoliaMachi).Assembly.GetManifestResourceStream($"Spectrum.Folia.Machi.{sceneId}.machi.br")
            ?? throw new InvalidDataException($"The Machi scene '{sceneId}' is missing.");
        using var brotli = new BrotliStream(stream, CompressionMode.Decompress);
        using var reader = new BinaryReader(brotli);
        var (weather, steam) = sceneId switch
        {
            "station" => (StationWeather, Array.Empty<SteamEmitter>()),
            "kowloon" => (KowloonWeather, KowloonSteam),
            "cruise" => (CruiseWeather, CruiseSteam),
            _ => (KonbiniWeather, KonbiniSteam)
        };
        var scene = new FoliaMachi(reader, cancellationToken, weather, steam, sceneId);
        cancellationToken.ThrowIfCancellationRequested();
        // Decoded geometry is read-only after construction. Keep only a weak reference
        // so a scene can serve other windows without extending its memory lifetime.
        DecodedScenes[sceneId] = new(scene);
        return scene;
    }

    internal static string ResolveSceneId(string requested, FoliaSong song)
    {
        if (requested is "konbini" or "station" or "kowloon" or "cruise")
            return requested;
        return (Hash("machi-scene:", song.Title, song.Artist) % 4) switch
        {
            1 => "station",
            2 => "kowloon",
            3 => "cruise",
            _ => "konbini"
        };
    }

    // Folia's visualizer seed hash uses UTF-16 code units with wrapping arithmetic.
    private static uint Hash(string prefix, string title, string artist)
    {
        uint hash = 2166136261;
        foreach (char code in prefix)
            hash = unchecked((hash ^ code) * 16777619u);
        foreach (char code in title)
            hash = unchecked((hash ^ code) * 16777619u);
        hash = unchecked((hash ^ '|') * 16777619u);
        foreach (char code in artist)
            hash = unchecked((hash ^ code) * 16777619u);
        return hash;
    }

    internal MachiCamera CreateCamera(float aspect, double ambientTime = 0, float motionWeight = 0,
        int focalLengthMm = AppSettings.MachiDefaultFocalLengthMm)
    {
        if (SceneId == "cruise") return CreateCruiseCamera(aspect, ambientTime, motionWeight, focalLengthMm);

        const float Degrees = MathF.PI / 180;
        float portrait = 1 - FoliaPainter.Ease((aspect - FullPortraitAspect) / (1 - FullPortraitAspect));
        Vector3 target = _fitCenter;
        float azimuth = _azimuth;
        float elevation = _elevation;
        float dolly = 1;
        float weight = motionWeight * motionWeight * (3 - 2 * motionWeight);
        if (motionWeight > 0)
        {
            azimuth += Degrees * weight * (15 * Wave(ambientTime, 67, 0) + 5 * Wave(ambientTime, 29, 1.3));
            elevation = Math.Clamp(elevation + Degrees * weight * 4 * Wave(ambientTime, 47, .7), 20 * Degrees, 70 * Degrees);
            dolly = MathF.Exp(-.08f * Wave(ambientTime, 41, 2.1) * weight);
            var panRight = new Vector3(MathF.Cos(_azimuth), 0, -MathF.Sin(_azimuth));
            var panBack = new Vector3(-MathF.Sin(_azimuth), 0, -MathF.Cos(_azimuth));
            target += weight * (.45f * Wave(ambientTime, 53, .4) * panRight + .3f * Wave(ambientTime, 71, 2.6) * panBack);
        }

        // The 24 mm height of a 35 mm frame sets the vertical angle at any aspect.
        float tanHalfFov = HalfFrameHeightMm / focalLengthMm;
        float halfFov = MathF.Atan(tanHalfFov);
        // A wider lens adds room below the set while keeping the top edge aimed
        // into the modeled district, even at the shallowest point of the orbit.
        elevation += MathF.Max(0, halfFov - DefaultHalfFov);
        Vector3 lyricBoardCenter = (_lyricBoardMin + _lyricBoardMax) * .5f;
        if (portrait > 0)
        {
            float zoomIn = FoliaPainter.Ease((focalLengthMm - AppSettings.MachiMinimumFocalLengthMm) /
                (float)(AppSettings.MachiMaximumFocalLengthMm - AppSettings.MachiMinimumFocalLengthMm));
            float boardPriority = float.Lerp(.07f, .64f, zoomIn);
            target += (lyricBoardCenter - _fitCenter) * (portrait * boardPriority);
        }
        Vector3 back = OrbitDirection(azimuth, elevation);
        Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        Vector3 up = Vector3.Cross(back, right);
        bool hasSpectrumTower = SceneId == "konbini";
        bool hasCanopyDisplay = SceneId == "station";
        if (hasSpectrumTower)
        {
            float closeUp = FoliaPainter.Ease((focalLengthMm - AppSettings.MachiDefaultFocalLengthMm) /
                (float)(AppSettings.MachiMaximumFocalLengthMm - AppSettings.MachiDefaultFocalLengthMm));
            target += up * (.52f * closeUp * (1 - portrait));
        }
        if (hasCanopyDisplay)
        {
            // The canopy and the truck's lyric board sit on opposite sides of this scene.
            // Center between their outside edges as horizontal space runs out.
            float narrow = 1 - FoliaPainter.Ease((aspect - FullPortraitAspect) / (1.5f - FullPortraitAspect));
            float lyricEdge = Vector3.Dot(lyricBoardCenter - target, right)
                - Vector3.Dot((_lyricBoardMax - _lyricBoardMin) * .5f, Vector3.Abs(right));
            float canopyEdge = Vector3.Dot(SpectrumDisplay.StationCenter - target, right)
                + MathF.Abs(right.X) * SpectrumDisplay.StationSize.X * .5f;
            target += right * (.5f * (lyricEdge + canopyEdge) * narrow);
        }

        // Fit the wide end to the actual portrait view. Increase the dolly distance
        // more slowly than the focal length so a longer lens can frame a detail.
        float framingTanHalfFov = HalfFrameHeightMm / MathF.Sqrt(AppSettings.MachiDefaultFocalLengthMm * focalLengthMm);
        if (portrait > 0)
            framingTanHalfFov = float.Lerp(framingTanHalfFov,
                HalfFrameHeightMm / MathF.Sqrt(AppSettings.MachiMinimumFocalLengthMm * focalLengthMm), portrait);
        float reserve = float.Lerp(SubtitleReserve, .025f, portrait);
        float verticalFill = float.Lerp(FramingLimit, .84f, portrait);
        float horizontalFill = float.Lerp(FramingLimit, .89f, portrait);
        float zoom = float.Lerp(_zoom, 1, portrait);
        float verticalFit = 1 / (framingTanHalfFov * (verticalFill - reserve) * zoom);
        float horizontalFit = portrait == 0 ? verticalFit / aspect
            : 1 / (framingTanHalfFov * float.Lerp(FramingLimit - SubtitleReserve, .89f, portrait) * zoom * aspect);
        float horizontalLimit = 1 / (framingTanHalfFov * horizontalFill * aspect);
        float minimumDistance = Near;
        float baselineDistance = Near;
        float blend = MovingFramingBlend * weight;
        Span<float> constraints = blend > 0 ? stackalloc float[3 * _framingPoints.Length + 2] : [];
        int constraintCount = 0;
        foreach (ref readonly FramingPoint point in _framingPoints.AsSpan())
        {
            Vector3 offset = point.World - target;
            var current = new Vector3(Vector3.Dot(offset, right), Vector3.Dot(offset, up), Vector3.Dot(offset, back));
            Vector3 authored = portrait == 0 ? point.Authored : Vector3.Lerp(point.Authored, current, portrait);
            float fitted = authored.Z + MathF.Max(MathF.Abs(authored.X) * horizontalFit, MathF.Abs(authored.Y) * verticalFit);
            baselineDistance = MathF.Max(baselineDistance, fitted);
            if (point.World.Y <= 0) continue;

            float y = current.Y / framingTanHalfFov;
            float horizontal = current.Z + MathF.Abs(current.X) * horizontalLimit;
            float top = (current.Z * verticalFill + y) / (verticalFill - reserve);
            float bottom = (current.Z * verticalFill - y) / (verticalFill + reserve);
            minimumDistance = MathF.Max(minimumDistance, MathF.Max(horizontal, MathF.Max(top, bottom)));
            if (blend > 0)
            {
                constraints[constraintCount++] = horizontal;
                constraints[constraintCount++] = top;
                constraints[constraintCount++] = bottom;
            }
        }

        float authoredDistance = baselineDistance * dolly;
        float distance = MathF.Max(authoredDistance, minimumDistance);
        if (blend > 0)
        {
            constraints[constraintCount++] = authoredDistance;
            constraints[constraintCount++] = Near;
            // Smooth the winning constraint as the camera moves. Referencing the exact
            // maximum keeps each exponential in range and the result keeps all margins.
            // Even together, terms below this cutoff are smaller than float precision.
            float cutoff = distance - 24 * blend;
            float sum = 0;
            foreach (float constraint in constraints[..constraintCount])
                if (constraint >= cutoff)
                    sum += MathF.Exp((constraint - distance) / blend);
            distance += blend * MathF.Log(sum);
        }
        if (portrait > 0)
        {
            // Keep the physical screen inside the portrait at long focal lengths, including during the orbit.
            float boardHorizontalLimit = 1 / (tanHalfFov * float.Lerp(1.15f, .84f, portrait) * aspect);
            float boardVerticalFill = float.Lerp(1.15f, .75f, portrait);
            float boardDistance = distance;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? _lyricBoardMin.X : _lyricBoardMax.X,
                    (corner & 2) == 0 ? _lyricBoardMin.Y : _lyricBoardMax.Y,
                    (corner & 4) == 0 ? _lyricBoardMin.Z : _lyricBoardMax.Z);
                Vector3 offset = point - target;
                float z = Vector3.Dot(offset, back);
                float y = Vector3.Dot(offset, up) / tanHalfFov;
                float horizontal = z + MathF.Abs(Vector3.Dot(offset, right)) * boardHorizontalLimit;
                float top = (z * boardVerticalFill + y) / (boardVerticalFill - reserve);
                float bottom = (z * boardVerticalFill - y) / (boardVerticalFill + reserve);
                boardDistance = MathF.Max(boardDistance, MathF.Max(horizontal, MathF.Max(top, bottom)));
            }
            // Extremely narrow windows can run out of depth before the entire set fits.
            distance = MathF.Min(float.Lerp(distance, boardDistance, portrait), Far - 20);
        }
        if (hasSpectrumTower || hasCanopyDisplay)
        {
            // Fit the physical display against the final focal length, which can
            // frame a tighter shot than the district fit above.
            const float edgeLimit = .94f;
            float horizontal = 1 / (tanHalfFov * edgeLimit * aspect);
            float upper = edgeLimit - reserve;
            float lower = edgeLimit + reserve;
            float displayDistance = Near;
            if (hasSpectrumTower)
            {
                FitDisplayCorner(SpectrumDisplay.TowerA);
                FitDisplayCorner(SpectrumDisplay.TowerB);
                FitDisplayCorner(SpectrumDisplay.TowerC);
                FitDisplayCorner(SpectrumDisplay.TowerA with { Y = SpectrumDisplay.TowerTop });
                FitDisplayCorner(SpectrumDisplay.TowerB with { Y = SpectrumDisplay.TowerTop });
                FitDisplayCorner(SpectrumDisplay.TowerC with { Y = SpectrumDisplay.TowerTop });
            }
            else
            {
                Vector3 canopy = SpectrumDisplay.StationCenter;
                Vector3 half = SpectrumDisplay.StationSize * .5f;
                for (int corner = 0; corner < 4; corner++)
                    FitDisplayCorner(canopy + new Vector3((corner & 1) == 0 ? -half.X : half.X,
                        (corner & 2) == 0 ? -half.Y : half.Y, 0));
                for (int corner = 0; corner < 8; corner++)
                    FitDisplayCorner(new Vector3((corner & 1) == 0 ? _lyricBoardMin.X : _lyricBoardMax.X,
                        (corner & 2) == 0 ? _lyricBoardMin.Y : _lyricBoardMax.Y,
                        (corner & 4) == 0 ? _lyricBoardMin.Z : _lyricBoardMax.Z));
            }
            // A quadratic transition avoids a visible change in dolly velocity
            // where the display first meets the framing constraint.
            const float transition = .4f;
            float blendDistance = MathF.Max(0, transition - MathF.Abs(distance - displayDistance));
            distance = MathF.Min(MathF.Max(distance, displayDistance) + blendDistance * blendDistance / (4 * transition), Far - 20);

            void FitDisplayCorner(Vector3 corner)
            {
                Vector3 offset = corner - target;
                float depth = Vector3.Dot(offset, back);
                float y = Vector3.Dot(offset, up) / tanHalfFov;
                float side = MathF.Abs(Vector3.Dot(offset, right)) * horizontal;
                float top = (depth * edgeLimit + y) / upper;
                float bottom = (depth * edgeLimit - y) / lower;
                displayDistance = MathF.Max(displayDistance, MathF.Max(depth + side, MathF.Max(top, bottom)));
            }
        }
        // Lower the optical axis so the set sits slightly above the subtitle area.
        Vector3 lookAt = target - up * (distance * tanHalfFov * reserve);
        Vector3 eye = lookAt + back * distance;
        float focusDistance = portrait == 0 ? distance : float.Lerp(distance, Vector3.Dot(eye - lyricBoardCenter, back), portrait);
        return BuildCamera(eye, lookAt, aspect, halfFov, focusDistance);
    }

    private static MachiCamera BuildCamera(Vector3 eye, Vector3 lookAt, float aspect, float halfFov, float focusDistance)
    {
        var view = Matrix4x4.CreateLookAt(eye, lookAt, Vector3.UnitY);
        float verticalFieldOfView = 2 * halfFov;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(verticalFieldOfView, aspect, Near, Far);
        var viewProjection = view * projection;
        // Screen-space axes for a world-space ray with unit forward depth. The W
        // column supplies device-depth coefficients and the near clipping distance.
        float invProjectionX = 1 / projection.M11, invProjectionY = 1 / projection.M22;
        var rayBasis = new Matrix4x4(
            view.M11 * invProjectionX, view.M21 * invProjectionX, view.M31 * invProjectionX, projection.M33,
            view.M12 * invProjectionY, view.M22 * invProjectionY, view.M32 * invProjectionY, projection.M43,
            -view.M13, -view.M23, -view.M33, Near,
            eye.X, eye.Y, eye.Z, 0);
        return new(viewProjection, view, projection, rayBasis, verticalFieldOfView, focusDistance);
    }

    private MachiCamera CreateCruiseCamera(float aspect, double ambientTime, float motionWeight, int focalLengthMm)
    {
        const float Degrees = MathF.PI / 180;
        const double OrbitSeconds = 88;
        float portrait = 1 - FoliaPainter.Ease((aspect - FullPortraitAspect) / (1 - FullPortraitAspect));
        float weight = motionWeight * motionWeight * (3 - 2 * motionWeight);
        float bowToStern = (1 - (float)Math.Cos(ambientTime % OrbitSeconds * (Math.Tau / OrbitSeconds))) * .5f;
        float azimuth = float.Lerp(_azimuth + 7 * Degrees * portrait,
            float.Lerp(34, -48, bowToStern) * Degrees, weight);
        float lens = (focalLengthMm - AppSettings.MachiMinimumFocalLengthMm) /
            (float)(AppSettings.MachiMaximumFocalLengthMm - AppSettings.MachiMinimumFocalLengthMm);
        float closeUp = FoliaPainter.Ease((focalLengthMm - AppSettings.MachiDefaultFocalLengthMm) /
            (float)(AppSettings.MachiMaximumFocalLengthMm - AppSettings.MachiDefaultFocalLengthMm));
        // Keep a shallow downward angle over the promenade through the bow-to-stern orbit.
        float elevation = (float.Lerp(9.5f, 5.5f, closeUp) + weight * MathF.Sin(MathF.PI * bowToStern)) * Degrees;
        Vector3 back = OrbitDirection(azimuth, elevation);
        Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        Vector3 up = Vector3.Cross(back, right);
        float tanHalfFov = HalfFrameHeightMm / focalLengthMm;
        // The long end is allowed to crop both ends of the hull in tall viewports.
        float horizontalFill = .86f + .22f * lens + .22f * closeUp;
        float verticalFill = .72f + .18f * lens;
        var frameSlope = new Vector2(aspect * horizontalFill, verticalFill) * tanHalfFov;

        Span<Vector3> localHull = stackalloc Vector3[_framingPoints.Length];
        Vector2 minimum = new(float.PositiveInfinity);
        Vector2 maximum = new(float.NegativeInfinity);
        for (int i = 0; i < _framingPoints.Length; i++)
        {
            Vector3 offset = _framingPoints[i].World - _fitCenter;
            var point = new Vector3(Vector3.Dot(offset, right), Vector3.Dot(offset, up), Vector3.Dot(offset, back));
            localHull[i] = point;
            var projected = new Vector2(point.X, point.Y);
            // At distance d a point requires |point.xy - shift| <= slope * (d - point.z).
            minimum = Vector2.Min(minimum, projected - frameSlope * point.Z);
            maximum = Vector2.Max(maximum, projected + frameSlope * point.Z);
        }
        Vector2 fitDistance = (maximum - minimum) / (2 * frameSlope);
        float distance = MathF.Max(34, MathF.Max(fitDistance.X, fitDistance.Y));
        distance = MathF.Min(distance * (1 + .045f * bowToStern * weight), Far - 24);
        foreach (ref var point in localHull)
            point.Z = 1 / (distance - point.Z);

        // Center the perspective silhouette by translating in the view plane.
        // Refining the shift accounts for the defining projected vertices changing.
        Vector2 shift = Vector2.Zero;
        for (int pass = 0; pass < 3; pass++)
        {
            minimum = new(float.PositiveInfinity);
            maximum = new(float.NegativeInfinity);
            Vector2 minimumInvDepth = default;
            Vector2 maximumInvDepth = default;
            foreach (ref readonly var point in localHull)
            {
                var projected = (new Vector2(point.X, point.Y) - shift) * point.Z;
                if (projected.X < minimum.X)
                {
                    minimum.X = projected.X;
                    minimumInvDepth.X = point.Z;
                }
                if (projected.Y < minimum.Y)
                {
                    minimum.Y = projected.Y;
                    minimumInvDepth.Y = point.Z;
                }
                if (projected.X > maximum.X)
                {
                    maximum.X = projected.X;
                    maximumInvDepth.X = point.Z;
                }
                if (projected.Y > maximum.Y)
                {
                    maximum.Y = projected.Y;
                    maximumInvDepth.Y = point.Z;
                }
            }
            shift += (minimum + maximum) / (minimumInvDepth + maximumInvDepth);
        }

        Vector3 lookAt = _fitCenter + right * shift.X + up * shift.Y;
        Vector3 board = (_lyricBoardMin + _lyricBoardMax) * .5f;
        float focusDistance = distance - Vector3.Dot(board - _fitCenter, back) * portrait;
        return BuildCamera(lookAt + back * distance, lookAt, aspect, MathF.Atan(tanHalfFov), focusDistance);
    }

    private static Vector3 OrbitDirection(float azimuth, float elevation) =>
        new(MathF.Sin(azimuth) * MathF.Cos(elevation), MathF.Sin(elevation), MathF.Cos(azimuth) * MathF.Cos(elevation));

    private static float Wave(double time, double period, double phase) =>
        (float)Math.Sin(time * (2 * Math.PI / period) + phase);

    private static int ReadCount(BinaryReader reader, int limit, int minimum = 1)
    {
        int value = reader.ReadInt32();
        return value >= minimum && value <= limit ? value : throw new InvalidDataException("Invalid Machi scene size.");
    }

    private static Vertex[] ReadVertices(Stream stream, int count, int extraVertices, string sceneId, CancellationToken cancellationToken,
        out Vector3 boardMin, out Vector3 boardMax)
    {
        const int BlockVertices = 2048;
        const int Stride = 32;
        var result = new Vertex[count + extraVertices];
        bool isKowloon = sceneId == "kowloon";
        bool isKonbini = sceneId == "konbini";
        boardMin = new(float.PositiveInfinity);
        boardMax = new(float.NegativeInfinity);
        Span<float> linear = stackalloc float[256];
        for (int i = 0; i < linear.Length; i++)
            linear[i] = ToLinear((byte)i);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BlockVertices * Stride);
        try
        {
            for (int start = 0; start < count; start += BlockVertices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = Math.Min(BlockVertices, count - start);
                Span<byte> bytes = buffer.AsSpan(0, length * Stride);
                stream.ReadExactly(bytes);
                ReadOnlySpan<PackedVertex> vertices = MemoryMarshal.Cast<byte, PackedVertex>(bytes);
                for (int i = 0; i < vertices.Length; i++)
                {
                    ref readonly PackedVertex source = ref vertices[i];
                    if (source.Material == 2)
                    {
                        var point = new Vector3(source.X, source.Y, source.Z);
                        boardMin = Vector3.Min(boardMin, point);
                        boardMax = Vector3.Max(boardMax, point);
                    }
                    if (isKowloon && IsKowloonLoudnessWindow(in source))
                    {
                        result[start + i] = KowloonMeterVertex(in source);
                        continue;
                    }
                    // Carry the original roof artwork and its atlas mapping onto the raised cap.
                    float y = isKonbini && IsKonbiniTowerLogo(in source)
                        ? source.Y + (SpectrumDisplay.TowerTop - SpectrumDisplay.TowerBase) : source.Y;
                    bool fixture = source.Material is 11 or CruiseWindowMaterial;
                    float auxiliaryV = source.Material switch
                    {
                        5 or 11 => FindNeonTag(sceneId, in source),
                        CruiseWindowMaterial => source.OverlayV,
                        _ => source.OverlayV / 16383.75f - 2
                    };
                    result[start + i] = new Vertex(
                        new(source.X, y, source.Z, source.Material),
                        new(linear[source.R], linear[source.G], linear[source.B], source.Gain / 16f),
                        new(source.Nx / 32767f, source.Ny / 32767f, source.Nz / 32767f,
                            fixture ? (float)BitConverter.UInt16BitsToHalf(source.U) :
                                source.Material == 12 ? source.U : source.U / 65535f),
                        new(fixture ? (float)BitConverter.UInt16BitsToHalf(source.V) : source.V / 65535f,
                            fixture ? (float)BitConverter.UInt16BitsToHalf(source.OverlayU) : source.OverlayU / 16383.75f - 2,
                            auxiliaryV, source.Surface));
                }
            }
            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static float ToLinear(byte source)
    {
        float srgb = source / 255f;
        return srgb <= .04045f ? srgb / 12.92f : MathF.Pow((srgb + .055f) / 1.055f, 2.4f);
    }
}
