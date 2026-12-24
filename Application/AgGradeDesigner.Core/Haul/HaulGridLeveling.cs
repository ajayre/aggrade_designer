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
            foreach (HaulPassDto Pass in Driven)
            {
                for (int Index = 0; Index < Pass.Cells.Length; Index++)
                {
                    int Cell = Pass.Cells[Index];
                    Copy.Existing[Cell / Source.Width, Cell % Source.Width] += Pass.ChangeM[Index];
                }
            }

            return Copy;
        }
    }
}
