using System.Runtime.CompilerServices;

using AgGradeDesigner.Core.Color;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Rendering.Vulkan;

using SkiaSharp;

namespace AgGradeDesigner.Rendering
{
    /// <summary>
    /// Proposed surface laid over the current ground in the haul 3D view.
    /// </summary>
    static internal partial class Field3DGeometryBuilder
    {
        /// <summary>Ground this close to the proposed surface counts as finished and gets no sheet.</summary>
        private const double PROPOSED_AT_GRADE_M = 0.01;

        /// <summary>Height above the ground at which the sheet reaches its full opacity.</summary>
        private const double PROPOSED_FULL_SHEET_M = 0.03;

        /// <summary>Most grid lines drawn across the longer side of the field.</summary>
        private const int PROPOSED_MAX_GRID_LINES = 30;

        /// <summary>Colour of the sheet. It is not in the elevation scale, so it cannot be read as an elevation.</summary>
        static internal readonly SKColor ProposedSheetColor = new SKColor(255, 255, 255, 150);

        /// <summary>Colour of the grid lines.</summary>
        static internal readonly SKColor ProposedLineColor = new SKColor(20, 24, 60);

        /// <summary>Distances between grid lines, in feet, from fine to coarse.</summary>
        static private readonly double[] ProposedGridSpacingsFt = { 10.0, 25.0, 50.0, 100.0, 200.0, 500.0, 1000.0 };

        /// <summary>Depth allowance for lines on the proposed surface when drawn on the processor, in screen pixels.</summary>
        private const double LINE_DEPTH_ROOM_PIXELS = 4.0;

        /// <summary>Metres in one foot.</summary>
        private const double METRES_PER_FOOT = 0.3048;

        /// <summary>Overlays by the ground geometry they belong to, so new ground gets a new overlay.</summary>
        static private readonly ConditionalWeakTable<GpuFieldStaticGeometry, ProposedOverlaySource> ProposedOverlays = new ConditionalWeakTable<GpuFieldStaticGeometry, ProposedOverlaySource>();

        /// <summary>
        /// Vertices of the proposed surface in model space.
        /// </summary>
        /// <param name="SolidVertices">Triangles of the whole surface, in elevation colours.</param>
        /// <param name="MeshVertices">Triangles of the see-through sheet.</param>
        /// <param name="LineVertices">Grid line segments.</param>
        internal sealed record ProposedOverlay(GpuVertex[] SolidVertices, GpuVertex[] MeshVertices, GpuVertex[] LineVertices);

        /// <summary>
        /// Overlay at true scale with the exaggerated copy made last.
        /// </summary>
        private sealed class ProposedOverlaySource
        {
            /// <summary>Overlay without vertical exaggeration, or null before it is built.</summary>
            public ProposedOverlay? TrueScale;

            /// <summary>Overlay with the exaggeration of <see cref="ExaggeratedFor"/>.</summary>
            public ProposedOverlay? Exaggerated;

            /// <summary>Camera values that <see cref="Exaggerated"/> was made with.</summary>
            public (double Exaggeration, double ReliefScale, double MinElevation, double ClearanceM) ExaggeratedFor;
        }

        /// <summary>
        /// Tells whether the proposed surface is drawn over the ground. Only the haul 3D view does that.
        /// </summary>
        /// <param name="Display">Display settings.</param>
        /// <param name="ContentView">Surface being drawn.</param>
        /// <param name="Surface">Field samples.</param>
        /// <param name="HaulRouteScrubIndex">Haul position pinned by the 3D view, or -1 in any other view.</param>
        /// <returns>True when the overlay is on and there is something to draw.</returns>
        static internal bool ShowsProposedOverlay
            (
            DisplaySettings Display,
            FieldContentView ContentView,
            FieldSurfaceSampler Surface,
            int HaulRouteScrubIndex
            )
        {
            return Display.DesignOverlay &&
                ContentView == FieldContentView.Haul &&
                HaulRouteScrubIndex >= 0 &&
                Surface.HaulLeveledIsBuilt &&
                Surface.HaulTarget.Length == Surface.HaulLeveled.Length;
        }

        /// <summary>
        /// Returns the overlay for the ground being drawn, building it only when the ground or the exaggeration changed.
        /// </summary>
        /// <param name="Ground">Cached ground geometry at true scale.</param>
        /// <param name="Surface">Field samples.</param>
        /// <param name="StorageCamera">Camera the ground geometry was stored with.</param>
        /// <param name="Camera">Active camera.</param>
        /// <returns>Overlay in the model space of the drawn ground.</returns>
        static private ProposedOverlay ResolveProposedOverlay
            (
            GpuFieldStaticGeometry Ground,
            FieldSurfaceSampler Surface,
            FieldCamera3D StorageCamera,
            FieldCamera3D Camera
            )
        {
            ProposedOverlaySource Source = ProposedOverlays.GetOrCreateValue(Ground);
            (double, double, double, double) For = (Camera.VerticalExaggeration, Camera.ReliefScale, Camera.MinElevation, Camera.GroundPlaneClearanceM);
            lock (Source)
            {
                Source.TrueScale ??= BuildProposedOverlay(Surface, StorageCamera);
                if (Source.Exaggerated == null || !For.Equals(Source.ExaggeratedFor))
                {
                    Source.Exaggerated = Exaggerate(Source.TrueScale, Camera);
                    Source.ExaggeratedFor = For;
                }

                return Source.Exaggerated;
            }
        }

        /// <summary>
        /// Applies the vertical exaggeration of the active camera.
        /// </summary>
        /// <param name="TrueScale">Overlay at true scale.</param>
        /// <param name="Camera">Active camera.</param>
        /// <returns>Overlay in the model space of the drawn ground.</returns>
        static private ProposedOverlay Exaggerate
            (
            ProposedOverlay TrueScale,
            FieldCamera3D Camera
            )
        {
            return new ProposedOverlay(
                RemapReliefVertexZ(TrueScale.SolidVertices, Camera),
                RemapReliefVertexZ(TrueScale.MeshVertices, Camera),
                RemapReliefVertexZ(TrueScale.LineVertices, Camera));
        }

        /// <summary>
        /// Builds the surface, the sheet and the grid lines from the finished heights of the haul.
        /// </summary>
        /// <param name="Surface">Field samples.</param>
        /// <param name="Camera">Camera the geometry is stored with.</param>
        /// <returns>Overlay at true scale.</returns>
        static internal ProposedOverlay BuildProposedOverlay
            (
            FieldSurfaceSampler Surface,
            FieldCamera3D Camera
            )
        {
            FieldLocalMetresProjection Projection = FieldLocalMetresProjection.FromSurface(Surface);
            int Width = Surface.SampleWidth;
            int Height = Surface.SampleHeight;

            GpuVertex Vertex(int Row, int Col, double LiftM, SKColor Color)
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Height - 1));
                double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Col / (Width - 1));
                (double EastM, double NorthM) = Projection.LatLonToFieldMetres(Lat, Lon);
                double ModelZ = Surface.HaulTarget[(Row * Width) + Col] + LiftM - Camera.MinElevation;
                return ToGpuVertex(EastM, NorthM, ModelZ, Color);
            }

            bool IsSample(int Row, int Col)
            {
                int Index = (Row * Width) + Col;
                return Surface.Valid[Index] && double.IsFinite(Surface.HaulTarget[Index]) && double.IsFinite(Surface.HaulLeveled[Index]);
            }

            // The sheet fades out where the ground is finished, otherwise the two surfaces would flicker through each other.
            GpuVertex SheetVertex(int Row, int Col)
            {
                int Index = (Row * Width) + Col;
                double AboveM = Surface.HaulTarget[Index] - Surface.HaulLeveled[Index];
                double Share = Math.Clamp((AboveM - PROPOSED_AT_GRADE_M) / (PROPOSED_FULL_SHEET_M - PROPOSED_AT_GRADE_M), 0.0, 1.0);
                return Vertex(Row, Col, 0.0, ProposedSheetColor.WithAlpha((byte)(ProposedSheetColor.Alpha * Share)));
            }

            // The same scale as the ground and the legend, so a colour means the same elevation on both.
            Surface.ComputeScalarRange(FieldContentView.Haul, out double VMin, out double VMax);
            (double West, double North) = Projection.LatLonToFieldMetres(Surface.MaxLat, Surface.MinLon);
            double East = Projection.LatLonToFieldMetres(Surface.MaxLat, Surface.MaxLon).EastM;
            double South = Projection.LatLonToFieldMetres(Surface.MinLat, Surface.MinLon).NorthM;
            double SampleEastM = (East - West) / (Width - 1);
            double SampleNorthM = (North - South) / (Height - 1);

            GpuVertex SolidVertex(int Row, int Col)
            {
                double HeightAt(int NearRow, int NearCol)
                {
                    int Near = (NearRow * Width) + NearCol;
                    bool OnSurface = NearRow >= 0 && NearRow < Height && NearCol >= 0 && NearCol < Width && IsSample(NearRow, NearCol);
                    return Surface.HaulTarget[OnSurface ? Near : (Row * Width) + Col];
                }

                // Light from the north-west, on slopes made as steep as the view shows them.
                double SlopeEast = (HeightAt(Row, Col + 1) - HeightAt(Row, Col - 1)) / (2.0 * SampleEastM) * Camera.ReliefScale;
                double SlopeNorth = (HeightAt(Row - 1, Col) - HeightAt(Row + 1, Col)) / (2.0 * SampleNorthM) * Camera.ReliefScale;
                double Shade = (SlopeEast - SlopeNorth + Math.Sqrt(2.0)) /
                    (2.0 * Math.Sqrt((SlopeEast * SlopeEast) + (SlopeNorth * SlopeNorth) + 1.0));
                SKColor Color = FieldRenderer.ArgbToSkia(NineBandColorScale.GetColor(Surface.HaulTarget[(Row * Width) + Col], VMin, VMax));
                return Vertex(Row, Col, 0.0, FieldRenderer.ModulateHillshadeColor(Color, Math.Clamp(Shade, 0.0, 1.0)));
            }

            List<GpuVertex>[] SolidRows = new List<GpuVertex>[Math.Max(0, Height - 1)];
            List<GpuVertex>[] Rows = new List<GpuVertex>[Math.Max(0, Height - 1)];
            Parallel.For(0, Rows.Length, Row =>
            {
                List<GpuVertex> Solid = new List<GpuVertex>();
                List<GpuVertex> Triangles = new List<GpuVertex>();
                SolidRows[Row] = Solid;
                Rows[Row] = Triangles;
                for (int Col = 0; Col < Width - 1; Col++)
                {
                    if (!IsSample(Row, Col) || !IsSample(Row, Col + 1) || !IsSample(Row + 1, Col) || !IsSample(Row + 1, Col + 1))
                        continue;

                    AddQuad(Solid, SolidVertex(Row, Col), SolidVertex(Row, Col + 1), SolidVertex(Row + 1, Col + 1), SolidVertex(Row + 1, Col));
                    GpuVertex NorthWest = SheetVertex(Row, Col);
                    GpuVertex NorthEast = SheetVertex(Row, Col + 1);
                    GpuVertex SouthEast = SheetVertex(Row + 1, Col + 1);
                    GpuVertex SouthWest = SheetVertex(Row + 1, Col);
                    if (NorthWest.A + NorthEast.A + SouthEast.A + SouthWest.A <= 0f)
                        continue;

                    AddQuad(Triangles, NorthWest, NorthEast, SouthEast, SouthWest);
                }
            });

            List<GpuVertex> Lines = new List<GpuVertex>();
            void AddLine(int Row, int Col, int NextRow, int NextCol)
            {
                if (!IsSample(Row, Col) || !IsSample(NextRow, NextCol))
                    return;

                // Lifted by the finished tolerance, so lines on finished ground stay whole.
                Lines.Add(Vertex(Row, Col, PROPOSED_AT_GRADE_M, ProposedLineColor));
                Lines.Add(Vertex(NextRow, NextCol, PROPOSED_AT_GRADE_M, ProposedLineColor));
            }

            double SpacingM = ResolveProposedGridSpacingM(Math.Max(East - West, North - South));
            foreach (int Row in GridLineSamples(North - South, SpacingM, Height))
            {
                for (int Col = 0; Col < Width - 1; Col++)
                    AddLine(Row, Col, Row, Col + 1);
            }

            foreach (int Col in GridLineSamples(East - West, SpacingM, Width))
            {
                for (int Row = 0; Row < Height - 1; Row++)
                    AddLine(Row, Col, Row + 1, Col);
            }

            return new ProposedOverlay(SolidRows.SelectMany(Row => Row).ToArray(), Rows.SelectMany(Row => Row).ToArray(), Lines.ToArray());
        }

        /// <summary>
        /// Adds the two triangles of one grid square.
        /// </summary>
        static private void AddQuad
            (
            List<GpuVertex> Vertices,
            GpuVertex NorthWest,
            GpuVertex NorthEast,
            GpuVertex SouthEast,
            GpuVertex SouthWest
            )
        {
            Vertices.Add(NorthWest);
            Vertices.Add(NorthEast);
            Vertices.Add(SouthEast);
            Vertices.Add(NorthWest);
            Vertices.Add(SouthEast);
            Vertices.Add(SouthWest);
        }

        /// <summary>
        /// Prepares the overlay for drawing without the graphics card, for computers where Vulkan does not run.
        /// </summary>
        /// <param name="Surface">Field samples.</param>
        /// <param name="ContentView">Surface that is drawn as the ground.</param>
        /// <param name="Camera">Active camera.</param>
        /// <returns>Overlay in the model space of the drawn ground.</returns>
        static internal ProposedOverlay PrepareProposedOverlay
            (
            FieldSurfaceSampler Surface,
            FieldContentView ContentView,
            FieldCamera3D Camera
            )
        {
            return Exaggerate(BuildProposedOverlay(Surface, CreateTrueScaleReliefStorageCamera(Surface, ContentView)), Camera);
        }

        /// <summary>
        /// Returns a function that projects overlay vertices to the screen the way <see cref="FieldCamera3D.Project"/> does.
        /// </summary>
        /// <param name="Surface">Field samples.</param>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Camera">Active camera.</param>
        /// <returns>Function from a vertex to its screen point and depth.</returns>
        static private Func<GpuVertex, (SKPoint Point, double Depth)> CreateProjection
            (
            FieldSurfaceSampler Surface,
            SKRect Viewport,
            FieldCamera3D Camera
            )
        {
            UTM.UTMCoordinate FieldCentre = ResolveFieldCentreUtm(Surface);
            double PivotEastM = FieldCentre.Easting - Camera.CentreUtm.Easting;
            double PivotNorthM = FieldCentre.Northing - Camera.CentreUtm.Northing;
            double CosH = Math.Cos(Camera.HeadingRad);
            double SinH = Math.Sin(Camera.HeadingRad);
            double CosP = Math.Cos(Camera.PitchRad);
            double SinP = Math.Sin(Camera.PitchRad);
            double Scale = Viewport.Height / Camera.DistanceM;
            return Vertex =>
            {
                double EastM = Vertex.EastM + PivotEastM;
                double NorthM = Vertex.NorthM + PivotNorthM;
                double Across = (EastM * CosH) - (NorthM * SinH);
                double Forward = (EastM * SinH) + (NorthM * CosH);
                double Up = (Vertex.ModelZ * CosP) - (Forward * SinP);
                return (
                    new SKPoint((float)(Viewport.MidX - (Across * Scale)), (float)(Viewport.MidY - (Up * Scale))),
                    (Forward * CosP) + (Vertex.ModelZ * SinP));
            };
        }

        /// <summary>
        /// Projects triangles and sorts them from back to front.
        /// </summary>
        /// <param name="Vertices">Triangle vertices.</param>
        /// <param name="Project">Projection to the screen.</param>
        /// <param name="Opacity">Opacity from 0 to 1, multiplied by the alpha of each vertex.</param>
        /// <returns>Screen triangles.</returns>
        static private List<MeshTriangle> ProjectTriangles
            (
            GpuVertex[] Vertices,
            Func<GpuVertex, (SKPoint Point, double Depth)> Project,
            double Opacity
            )
        {
            SKColor ColorOf(GpuVertex Vertex)
            {
                return new SKColor(
                    (byte)(Vertex.R * COLOR_CHANNEL_MAX),
                    (byte)(Vertex.G * COLOR_CHANNEL_MAX),
                    (byte)(Vertex.B * COLOR_CHANNEL_MAX),
                    (byte)(Vertex.A * Opacity * COLOR_CHANNEL_MAX));
            }

            List<MeshTriangle> Triangles = new List<MeshTriangle>(Vertices.Length / 3);
            for (int First = 0; First + 2 < Vertices.Length; First += 3)
            {
                (SKPoint A, double DepthA) = Project(Vertices[First]);
                (SKPoint B, double DepthB) = Project(Vertices[First + 1]);
                (SKPoint C, double DepthC) = Project(Vertices[First + 2]);
                Triangles.Add(new MeshTriangle
                {
                    P0 = A,
                    P1 = B,
                    P2 = C,
                    C0 = ColorOf(Vertices[First]),
                    C1 = ColorOf(Vertices[First + 1]),
                    C2 = ColorOf(Vertices[First + 2]),
                    D0 = DepthA,
                    D1 = DepthB,
                    D2 = DepthC,
                    Depth = (DepthA + DepthB + DepthC) / 3.0
                });
            }

            Triangles.Sort((Left, Right) => Left.Depth.CompareTo(Right.Depth));
            return Triangles;
        }

        /// <summary>
        /// Draws triangles in the order given.
        /// </summary>
        /// <param name="Canvas">Target canvas.</param>
        /// <param name="Triangles">Screen triangles.</param>
        static private void DrawTriangles
            (
            SKCanvas Canvas,
            IReadOnlyCollection<MeshTriangle> Triangles
            )
        {
            if (Triangles.Count == 0)
                return;

            using SKPaint Paint = new SKPaint { Style = SKPaintStyle.Fill, Color = SKColors.White };
            Canvas.DrawVertices(
                SKVertexMode.Triangles,
                Triangles.SelectMany(Triangle => new[] { Triangle.P0, Triangle.P1, Triangle.P2 }).ToArray(),
                null,
                Triangles.SelectMany(Triangle => new[] { Triangle.C0, Triangle.C1, Triangle.C2 }).ToArray(),
                Paint);
        }

        /// <summary>
        /// Draws the whole proposed surface without the graphics card. It goes under the ground.
        /// </summary>
        /// <param name="Canvas">Target canvas.</param>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Overlay">Prepared overlay.</param>
        /// <param name="Surface">Field samples.</param>
        /// <param name="Camera">Active camera.</param>
        /// <param name="Opacity">Opacity from 0 to 1.</param>
        /// <returns>Depth of the drawn surface.</returns>
        static internal MeshDepthBuffer DrawProposedSolid
            (
            SKCanvas Canvas,
            SKRect Viewport,
            ProposedOverlay Overlay,
            FieldSurfaceSampler Surface,
            FieldCamera3D Camera,
            double Opacity
            )
        {
            List<MeshTriangle> Triangles = ProjectTriangles(Overlay.SolidVertices, CreateProjection(Surface, Viewport, Camera), Opacity: 1.0);

            // One layer, so slopes that overlap on screen do not show through each other.
            using SKPaint LayerPaint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(Opacity * byte.MaxValue)) };
            Canvas.SaveLayer(LayerPaint);
            DrawTriangles(Canvas, Triangles);
            Canvas.Restore();
            return MeshDepthBuffer.Build(Viewport, Triangles);
        }

        /// <summary>
        /// Draws the sheet and the grid lines without the graphics card.
        /// </summary>
        /// <param name="Canvas">Target canvas, with the ground already drawn.</param>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Overlay">Prepared overlay.</param>
        /// <param name="Surface">Field samples.</param>
        /// <param name="Camera">Active camera.</param>
        /// <param name="Depth">Depth of the ground, or of the proposed surface when the ground is hidden.</param>
        /// <param name="GroundOpacity">Opacity of the ground from 0 to 1.</param>
        static internal void DrawProposedOverlay
            (
            SKCanvas Canvas,
            SKRect Viewport,
            ProposedOverlay Overlay,
            FieldSurfaceSampler Surface,
            FieldCamera3D Camera,
            MeshDepthBuffer Depth,
            float GroundOpacity
            )
        {
            Func<GpuVertex, (SKPoint Point, double Depth)> Project = CreateProjection(Surface, Viewport, Camera);
            float ComparisonOpacity = GpuFieldFrame.ProposedComparisonOpacity(GroundOpacity);

            // The depth buffer is coarse, so lines lying on their own surface need some room, or they come out dashed.
            double RoomM = ComparisonOpacity > 0f ? 0.0 : LINE_DEPTH_ROOM_PIXELS * Camera.DistanceM / Viewport.Height;
            using SKPaint LinePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.75f
            };

            void DrawLines(float Opacity, bool HideBehindGround)
            {
                LinePaint.Color = ProposedLineColor.WithAlpha((byte)(byte.MaxValue * Opacity));
                List<SKPoint> Points = new List<SKPoint>();
                for (int Index = 0; Index + 1 < Overlay.LineVertices.Length; Index += 2)
                {
                    (SKPoint From, double FromDepth) = Project(Overlay.LineVertices[Index]);
                    (SKPoint To, double ToDepth) = Project(Overlay.LineVertices[Index + 1]);
                    if (HideBehindGround &&
                        !Depth.IsVisible((From.X + To.X) / 2f, (From.Y + To.Y) / 2f, ((FromDepth + ToDepth) / 2.0) + RoomM))
                        continue;

                    Points.Add(From);
                    Points.Add(To);
                }

                Canvas.DrawPoints(SKPointMode.Lines, Points.ToArray(), LinePaint);
            }

            if (ComparisonOpacity > 0f)
            {
                DrawLines(GpuFieldFrame.HIDDEN_LINE_OPACITY * ComparisonOpacity, HideBehindGround: false);
                DrawTriangles(Canvas, ProjectTriangles(Overlay.MeshVertices, Project, ComparisonOpacity)
                    .Where(Triangle => Depth.IsVisible(
                        (Triangle.P0.X + Triangle.P1.X + Triangle.P2.X) / 3f,
                        (Triangle.P0.Y + Triangle.P1.Y + Triangle.P2.Y) / 3f,
                        Triangle.Depth))
                    .ToList());
            }

            DrawLines(1f, HideBehindGround: true);
        }

        /// <summary>
        /// Chooses the distance between grid lines from the size of the field.
        /// </summary>
        /// <param name="LongestSideM">Longer side of the field in metres.</param>
        /// <returns>Distance between lines in metres.</returns>
        static internal double ResolveProposedGridSpacingM
            (
            double LongestSideM
            )
        {
            foreach (double SpacingFt in ProposedGridSpacingsFt)
            {
                if (LongestSideM / (SpacingFt * METRES_PER_FOOT) <= PROPOSED_MAX_GRID_LINES)
                    return SpacingFt * METRES_PER_FOOT;
            }

            return LongestSideM / PROPOSED_MAX_GRID_LINES;
        }

        /// <summary>
        /// Lists the sample rows or columns that carry a grid line.
        /// </summary>
        /// <param name="LengthM">Length across the lines in metres.</param>
        /// <param name="SpacingM">Distance between lines in metres.</param>
        /// <param name="SampleCount">Samples along the length.</param>
        /// <returns>Sample indices, each once.</returns>
        static private IEnumerable<int> GridLineSamples
            (
            double LengthM,
            double SpacingM,
            int SampleCount
            )
        {
            if (LengthM <= 0.0 || SampleCount < 2)
                return Array.Empty<int>();

            return Enumerable.Range(0, (int)(LengthM / SpacingM) + 1)
                .Select(Line => (int)Math.Round(Line * SpacingM / LengthM * (SampleCount - 1)))
                .Distinct();
        }
    }
}
