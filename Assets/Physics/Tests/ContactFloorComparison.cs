using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// The 4b-1 blob drop on a floor made from the contact constraint (a plane substrate).
    ///
    /// History. 4b-1 dropped its blob onto FloorPlane, a stopgap position clamp. In 4b-2b
    /// the floor became a substrate, and for one step both floors existed so the same drop
    /// could be run on each, side by side. They agreed to 0.01% (peak squash 0.6292 against
    /// 0.6291, resting height 0.8784 against 0.8783), the developer saw the numbers, and
    /// FloorPlane was removed. That last side-by-side run is kept, unedited, in
    /// outputs/4b-2b/floor_blob_drop_side_by_side_2026-10-10.txt (and the squashed-tet press,
    /// identical on both floors, in floor_squashed_tet_side_by_side_2026-10-10.txt).
    ///
    /// What remains is a regression test: the drop must keep giving the result recorded
    /// then. FloorPlane was never the reference for what is correct (developer, 2026-10-09);
    /// its numbers are quoted for the record only.
    /// </summary>
    public class ContactFloorComparison
    {
        // Recorded 2026-10-10, on the last run with both floors present.
        const float RecordedPeakSquash = 0.6292f, RecordedRestingHeight = 0.8784f;     // on the contact floor
        const float FloorPlanePeakSquash = 0.6291f, FloorPlaneRestingHeight = 0.8783f; // on the old FloorPlane

        static double Off(double value, double reference) => Math.Abs(value - reference) / Math.Abs(reference);

        /// <summary>
        /// Asserted: no inverted tets, the blob settles, and peak squash and resting height
        /// stay within 1% of the recorded result.
        /// Control: a deliberately wrong floor, an interface 1 m thick instead of 1 mm, which
        /// is 1000 times softer and lets the blob sink in. It must be more than 10% off the
        /// record. If it were not, this test would pass whatever the floor was.
        /// </summary>
        [Test, Timeout(600000)]
        public void BlobDrop_OnTheContactFloor_MatchesItsRecordedResult()
        {
            var settings = new BlobScenarioSettings();
            var mattress = new BlobScenarioSettings { floorThickness = 1f };

            var (drop, inverted, depth)             = BlobDropMeasurements.Run(settings, 8f);
            var (soft, softInverted, softDepth)     = BlobDropMeasurements.Run(mattress, 8f);
            BlobDropMeasurements.Trace n = drop[0], c = soft[0];

            double peakOff = Off(n.peakSquash, RecordedPeakSquash), restOff = Off(n.settledRatio, RecordedRestingHeight);
            double controlOff = Math.Max(Off(c.peakSquash, RecordedPeakSquash), Off(c.settledRatio, RecordedRestingHeight));

            var s = settings;
            var report = new StringBuilder();
            report.AppendLine($"The 4b-1 blob drop: blob {F(s.blobSize, 2)} m wide, {s.cellsAcross}^3 cells, dropped from {F(s.dropHeight, 2)} m, {s.substeps} substeps, 30 Hz, 8 s,");
            report.AppendLine($"E {F(s.material.firmness, 0)} Pa, K/E {F(s.material.volumeRatio, 0)}, floor friction {F(s.floorFriction, 1)}.");
            report.AppendLine("The floor is a plane substrate touched through the contact constraint (default interface: 1 mm, 100 kPa, one-sided).");
            report.AppendLine("'recorded' = this drop on 2026-10-10. 'old FloorPlane' = the 4b-1 stopgap's result on the same day, for the record;");
            report.AppendLine("the two ran side by side then (floor_blob_drop_side_by_side_2026-10-10.txt) and FloorPlane has since been removed.");
            report.AppendLine("Height ratio = current height / rest height (1 = undeformed).");
            report.AppendLine();
            report.AppendLine("                                   now         recorded    difference    old FloorPlane    CONTROL 1 m thick interface");
            report.AppendLine($"touchdown                          {F(n.touchdown, 2),6} s                                                    {F(c.touchdown, 2),9} s");
            report.AppendLine($"peak squash (lowest height ratio)  {F(n.peakSquash, 4),8}    {F(RecordedPeakSquash, 4),8}     {F(peakOff * 100, 2),7}%    {F(FloorPlanePeakSquash, 4),12}     {F(c.peakSquash, 4),11}");
            report.AppendLine($"resting height ratio               {F(n.settledRatio, 4),8}    {F(RecordedRestingHeight, 4),8}     {F(restOff * 100, 2),7}%    {F(FloorPlaneRestingHeight, 4),12}     {F(c.settledRatio, 4),11}");
            report.AppendLine($"wobble period                      {F(n.wobblePeriod, 3),6} s                                                    {F(c.wobblePeriod, 3),9} s");
            report.AppendLine($"height still varying, last second  {F(n.lateChange, 5),8}                                                   {F(c.lateChange, 5),11}");
            report.AppendLine($"most inverted tets at any step     {inverted,8}                                                   {softInverted,11}");
            report.AppendLine($"deepest below the floor            {F(depth * 1000, 2),5} mm                                                  {F(softDepth * 1000, 2),8} mm");
            report.AppendLine();
            report.AppendLine("Pass: 0 inverted tets; height settled (varying under 0.005 in the last second); peak squash and resting height within 1% of the record.");
            report.AppendLine($"CONTROL: the 1 m interface is {F(controlOff * 100, 1)}% off the record on its worse figure (must exceed 10%).");
            report.AppendLine("The depth below the floor on impact is the hard volume floors winning over the contact for a substep, as in 4b-1 (TDD §3.4).");
            Write("4b-2b", "floor_blob_drop", report.ToString());

            Assert.AreEqual(0, inverted, "a tet inverted");
            Assert.Less(n.lateChange, 0.005f, "the blob did not settle");
            Assert.Less(peakOff, 0.01, "peak squash has moved from the recorded result");
            Assert.Less(restOff, 0.01, "resting height has moved from the recorded result");
            Assert.Greater(controlOff, 0.10, "control: a floor 1000x softer should not look like the recorded one");
        }
    }
}
