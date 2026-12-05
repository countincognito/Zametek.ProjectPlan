namespace Zametek.Data.ProjectPlan.v0_6_1
{
    [Serializable]
    public record WindowPlacementModel
    {
        public double X { get; init; }

        public double Y { get; init; }

        public double Width { get; init; }

        public double Height { get; init; }

        public bool IsMaximized { get; init; }
    }
}
