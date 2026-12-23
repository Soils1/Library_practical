using Library.Api.Entities;

namespace Library.Api.Security;

public static class OrderRules
{
    public static bool CanTransition(string current, string next)
    {
        if (current == next)
        {
            return true;
        }

        return current switch
        {
            OrderStatuses.New => next is OrderStatuses.Processing or OrderStatuses.Cancelled,
            OrderStatuses.Processing => next is OrderStatuses.Ready or OrderStatuses.Cancelled,
            OrderStatuses.Ready => next is OrderStatuses.Completed or OrderStatuses.Cancelled,
            _ => false
        };
    }

    public static bool CanCancel(string status) =>
        status is OrderStatuses.New or OrderStatuses.Processing or OrderStatuses.Ready;
}
