namespace CafeHub.Application.Seeding
{
    public sealed class SeedRunState
    {
        private readonly List<SeedCafeState> cafes = [];
        private readonly List<SeedSecret> secrets = [];

        public Guid NagmaPlanVersionId { get; set; }

        public Guid QamarPlanVersionId { get; set; }

        public IReadOnlyList<SeedCafeState> Cafes => cafes;

        public IReadOnlyList<SeedSecret> Secrets => secrets;

        public SeedCafeState GetOrAddCafe(string slug, string name)
        {
            var cafe = cafes.FirstOrDefault(item => string.Equals(item.Slug, slug, StringComparison.Ordinal));
            if (cafe is not null)
            {
                return cafe;
            }

            cafe = new SeedCafeState(slug, name);
            cafes.Add(cafe);
            return cafe;
        }

        public void AddSecret(string kind, string cafeSlug, string name, string value)
        {
            secrets.Add(new SeedSecret(kind, cafeSlug, name, value));
        }

        public void Reset()
        {
            NagmaPlanVersionId = Guid.Empty;
            QamarPlanVersionId = Guid.Empty;
            cafes.Clear();
            secrets.Clear();
        }
    }

    public sealed class SeedCafeState(string slug, string name)
    {
        public string Slug { get; } = slug;

        public string Name { get; } = name;

        public List<SeedAccountSummary> Accounts { get; } = [];

        public List<SeedBranchState> Branches { get; } = [];

        public List<SeedProductState> Products { get; } = [];

        public SeedHistoryState History { get; } = new();

        public List<string> WifiVoucherExamples { get; } = [];

        public string? WifiQrPath { get; set; }

        public string? WifiQrUrl { get; set; }

        public SeedBranchState GetOrAddBranch(string branchName, Guid branchId)
        {
            var branch = Branches.FirstOrDefault(
                item => string.Equals(item.Name, branchName, StringComparison.Ordinal));
            if (branch is not null)
            {
                return branch;
            }

            branch = new SeedBranchState(branchName, branchId);
            Branches.Add(branch);
            return branch;
        }
    }

    public sealed class SeedBranchState(string name, Guid id)
    {
        public string Name { get; } = name;

        public Guid Id { get; } = id;

        public List<SeedTableSummary> Tables { get; } = [];
    }

    public sealed record SeedProductState(
        Guid Id,
        string Name,
        Guid DefaultSizeId,
        decimal DefaultPrice,
        string? StationName);

    public sealed class SeedHistoryState
    {
        public string? GuestOrderReference { get; set; }

        public string? GuestBillReference { get; set; }

        public List<SeedHistoryPayment> ConfirmedPayments { get; } = [];

        public List<SeedHistoryOrderRef> RejectedOrders { get; } = [];

        public List<Guid> OpenBillIds { get; } = [];
    }

    public sealed record SeedHistoryPayment(
        Guid PaymentId,
        Guid BillId,
        string BillReference,
        decimal Amount,
        DateTimeOffset At);

    public sealed record SeedHistoryOrderRef(Guid Id, DateTimeOffset At);
}
