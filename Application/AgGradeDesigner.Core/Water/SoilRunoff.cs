namespace AgGradeDesigner.Core.Water
{
    /// <summary>The soil textures TR-55 gives a hydrologic soil group for, from coarse to fine.</summary>
    public enum SoilType
    {
        /// <summary>Sand. Hydrologic soil group A.</summary>
        Sand,

        /// <summary>Loamy sand. Hydrologic soil group A.</summary>
        LoamySand,

        /// <summary>Sandy loam. Hydrologic soil group A.</summary>
        SandyLoam,

        /// <summary>Loam. Hydrologic soil group B.</summary>
        Loam,

        /// <summary>Silt loam. Hydrologic soil group B.</summary>
        SiltLoam,

        /// <summary>Sandy clay loam. Hydrologic soil group C.</summary>
        SandyClayLoam,

        /// <summary>Clay loam. Hydrologic soil group D.</summary>
        ClayLoam,

        /// <summary>Silty clay loam. Hydrologic soil group D.</summary>
        SiltyClayLoam,

        /// <summary>Sandy clay. Hydrologic soil group D.</summary>
        SandyClay,

        /// <summary>Silty clay. Hydrologic soil group D.</summary>
        SiltyClay,

        /// <summary>Clay. Hydrologic soil group D.</summary>
        Clay,
    }

    /// <summary>How wet the ground is before the storm.</summary>
    public enum SoilWetness
    {
        /// <summary>Dry, antecedent runoff condition I.</summary>
        Dry,

        /// <summary>In between, antecedent runoff condition II.</summary>
        Normal,

        /// <summary>Wet from earlier rain, antecedent runoff condition III.</summary>
        Wet,
    }

    /// <summary>
    /// Turns soil and wetness into an SCS curve number and back. The numbers are those of USDA TR-55 for newly graded ground
    /// without plants.
    /// </summary>
    public static class SoilRunoff
    {
        /// <summary>A curve number this far from the one of a choice is still shown as that choice.</summary>
        private const int NEAR = 1;

        /// <summary>
        /// Gives the curve number of bare graded ground.
        /// </summary>
        /// <param name="Soil">What the ground is made of.</param>
        /// <param name="Wetness">How wet it is.</param>
        /// <returns>Whole curve number.</returns>
        public static uint CurveNumber
            (
            SoilType Soil,
            SoilWetness Wetness
            )
        {
            double Normal = Soil switch
            {
                SoilType.Sand or SoilType.LoamySand or SoilType.SandyLoam => 77.0,
                SoilType.Loam or SoilType.SiltLoam => 86.0,
                SoilType.SandyClayLoam => 91.0,
                _ => 94.0,
            };
            return (uint)Math.Round(Wetness switch
            {
                SoilWetness.Dry => 4.2 * Normal / (10.0 - (0.058 * Normal)),
                SoilWetness.Wet => 23.0 * Normal / (10.0 + (0.13 * Normal)),
                _ => Normal,
            });
        }

        /// <summary>
        /// Finds the soil and wetness a curve number stands for.
        /// </summary>
        /// <param name="CurveNumber">Curve number.</param>
        /// <returns>The first choice with that number or the one next to it, or null when there is none. Several soils share a number.</returns>
        public static (SoilType Soil, SoilWetness Wetness)? Find
            (
            uint CurveNumber
            )
        {
            // Normal ground goes first when two are equally near.
            var Nearest = (from Wetness in new[] { SoilWetness.Normal, SoilWetness.Wet, SoilWetness.Dry }
                           from Soil in Enum.GetValues<SoilType>()
                           select (Soil, Wetness, Away: Math.Abs((int)SoilRunoff.CurveNumber(Soil, Wetness) - (long)CurveNumber)))
                .MinBy(Each => Each.Away);
            return Nearest.Away <= NEAR ? (Nearest.Soil, Nearest.Wetness) : null;
        }
    }
}
