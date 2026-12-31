namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// What the feature editor is doing. Independent of the sidebar map tools.
    /// </summary>
    public enum FeatureEditMode
    {
        /// <summary>No well, road, reference-point, or exclusion edit is in progress.</summary>
        None = 0,

        /// <summary>Clicks place new well centres until Save.</summary>
        AddWells = 1,

        /// <summary>Clicks append centreline vertices for one new road until Save.</summary>
        AddRoad = 2,

        /// <summary>The pad centre of one existing well can be dragged until Save.</summary>
        EditWell = 3,

        /// <summary>The centreline vertices of one existing road can be dragged until Save.</summary>
        EditRoad = 4,

        /// <summary>Clicks place new reference points until Save.</summary>
        AddReferencePoints = 5,

        /// <summary>One existing reference point can be moved until Save.</summary>
        EditReferencePoint = 6,

        /// <summary>Clicks along the field edge lay one new road just inside it until Save.</summary>
        AddEdgeRoad = 7,

        /// <summary>Clicks append the corners of one new exclusion until Save.</summary>
        AddExclusion = 8,

        /// <summary>The corners of one existing exclusion can be dragged until Save.</summary>
        EditExclusion = 9,

        /// <summary>Clicks mark one new field exit on the field edge until Save.</summary>
        AddExit = 10,

        /// <summary>The ends of one existing field exit can be dragged along the field edge until Save.</summary>
        EditExit = 11,

        /// <summary>A click places the center pivot, and another click moves it, until Save.</summary>
        AddPivot = 12,

        /// <summary>The center pivot can be dragged and its arm changed until Save.</summary>
        EditPivot = 13,
    }
}
