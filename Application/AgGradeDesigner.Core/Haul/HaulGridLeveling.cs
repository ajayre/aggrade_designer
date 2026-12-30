namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Works out the ground after some of the hauls have been driven.
    /// </summary>
    public static class HaulGridLeveling
    {
        /// <summary>
        /// Applies the cuts and fills of the given hauls to a copy of the ground.
        /// </summary>
        /// <param name="Source">Ground before any haul.</param>
        /// <param name="Driven">Hauls already driven.</param>
        /// <returns>New grid with the changed ground. The source is not changed.</returns>
        public static HaulGrid BuildAfterPasses
            (
            HaulGrid Source,
            IReadOnlyList<HaulPassDto> Driven
            )
        {
            HaulGrid Copy = Source.WithOwnGround();
            Drive(Copy, Driven, 0, Driven.Count);
            return Copy;
        }

        /// <summary>
        /// Changes the ground by what some of the hauls cut and fill.
        /// </summary>
        /// <param name="Ground">Grid with ground of its own. It is changed.</param>
        /// <param name="Hauls">Hauls in driving order.</param>
        /// <param name="From">First haul to drive, from 0.</param>
        /// <param name="To">Haul to stop before.</param>
        public static void Drive
            (
            HaulGrid Ground,
            IReadOnlyList<HaulPassDto> Hauls,
            int From,
            int To
            )
        {
            for (int Haul = From; Haul < To; Haul++)
            {
                HaulPassDto Pass = Hauls[Haul];
                for (int Index = 0; Index < Pass.Cells.Length; Index++)
                {
                    int Cell = Pass.Cells[Index];
                    Ground.Existing[Cell / Ground.Width, Cell % Ground.Width] += Pass.ChangeM[Index];
                }
            }
        }
    }
}
