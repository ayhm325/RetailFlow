namespace RetailFlow.Application.Common;

public class IdempotencyPayloadMismatchException : Exception
{
    public IdempotencyPayloadMismatchException(string message)
        : base(message)
    {
    }
}
