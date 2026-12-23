using Library.Api.Entities;
using Library.Api.Security;
using Xunit;

namespace Library.Tests;

public sealed class OrderRulesTests
{
    [Theory]
    [InlineData(OrderStatuses.New, OrderStatuses.Processing)]
    [InlineData(OrderStatuses.New, OrderStatuses.Cancelled)]
    [InlineData(OrderStatuses.Processing, OrderStatuses.Ready)]
    [InlineData(OrderStatuses.Processing, OrderStatuses.Cancelled)]
    [InlineData(OrderStatuses.Ready, OrderStatuses.Completed)]
    [InlineData(OrderStatuses.Ready, OrderStatuses.Cancelled)]
    public void CanTransition_AllowsValidMoves(string current, string next)
    {
        Assert.True(OrderRules.CanTransition(current, next));
    }

    [Theory]
    [InlineData(OrderStatuses.New, OrderStatuses.Ready)]
    [InlineData(OrderStatuses.Completed, OrderStatuses.Cancelled)]
    [InlineData(OrderStatuses.Cancelled, OrderStatuses.New)]
    [InlineData(OrderStatuses.Processing, OrderStatuses.Completed)]
    public void CanTransition_RejectsInvalidMoves(string current, string next)
    {
        Assert.False(OrderRules.CanTransition(current, next));
    }
}
