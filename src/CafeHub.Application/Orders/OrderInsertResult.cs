namespace CafeHub.Application.Orders
{
    public sealed record OrderInsertResult(SubmitOrderResult Result, bool AlreadyExisted);
}
