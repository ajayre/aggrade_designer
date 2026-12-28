using System.Diagnostics;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.TestFixtures;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Verifies that the haul calculation can be cancelled.
    /// </summary>
    public sealed class HaulCancelTests
    {
        /// <summary>Longest wait after Cancel. It leaves room for a busy computer.</summary>
        private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(15);

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Keeps the test output.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public HaulCancelTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// The engine stops soon after Cancel, early in the run and while it is planning.
        /// </summary>
        /// <param name="PlannedShare">Share of the work done before the cancel, or below zero to cancel by time.</param>
        [Theory]
        [InlineData(-1.0)]
        [InlineData(0.3)]
        [InlineData(0.9)]
        public void Cancel_StopsTheEngine
            (
            double PlannedShare
            )
        {
            AgdImportResult Import = AgdService.Import(Path.Combine(TestDataPaths.TestDataDirectory, "TheShop2_2ft.agd"));
            ProjectDocument Project = new ProjectDocument { Survey = Import.Survey, DesignParameters = Import.Parameters, DesignGrid = Import.Grid };
            using CancellationTokenSource Cts = new CancellationTokenSource();
            Stopwatch Since = new Stopwatch();
            Cts.Token.Register(Since.Start);
            if (PlannedShare < 0.0)
                Cts.CancelAfter(300);

            Stopwatch Total = Stopwatch.StartNew();
            Assert.ThrowsAny<OperationCanceledException>(() => HaulEngineService.Generate(
                Project,
                Project.HaulSettings,
                new CancelAt(PlannedShare, Cts),
                Cts.Token));

            _Output.WriteLine($"share={PlannedShare} total={Total.Elapsed.TotalSeconds:F2}s stopped after {Since.Elapsed.TotalSeconds:F2}s");
            Assert.True(Since.Elapsed < LongestWait, $"The engine ran on for {Since.Elapsed.TotalSeconds:F1} s.");
        }

        /// <summary>
        /// Cancels when enough of the work is done.
        /// </summary>
        private sealed class CancelAt : IProgress<HaulBuilder.HaulProgress>
        {
            private readonly double _Share;
            private readonly CancellationTokenSource _Cts;

            public CancelAt
                (
                double Share,
                CancellationTokenSource Cts
                )
            {
                _Share = Share;
                _Cts = Cts;
            }

            public void Report
                (
                HaulBuilder.HaulProgress Value
                )
            {
                if (_Share >= 0.0 && Value.Share >= _Share)
                    _Cts.Cancel();
            }
        }
    }
}
