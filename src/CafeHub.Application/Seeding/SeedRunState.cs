namespace CafeHub.Application.Seeding
{
    public sealed class SeedRunState
    {
        public Guid NagmaPlanVersionId { get; set; }

        public Guid QamarPlanVersionId { get; set; }

        public void Reset()
        {
            NagmaPlanVersionId = Guid.Empty;
            QamarPlanVersionId = Guid.Empty;
        }
    }
}
