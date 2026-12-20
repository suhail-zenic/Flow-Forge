using FlowForge.Core.Nodes;

namespace FlowForge.Tests;

public sealed class ConditionNodeTests
{
    [Theory]
    [InlineData("120", "greater_than", "100", true)]
    [InlineData("9", "greater_than", "10", false)]     // numeric, not lexical, comparison
    [InlineData("1.50", "equals", "1.5", true)]
    [InlineData("abc", "equals", "ABC", false)]
    [InlineData("Hello World", "contains", "world", true)]
    [InlineData("Hello", "not_contains", "xyz", true)]
    [InlineData("3", "less_than", "4", true)]
    [InlineData("", "is_empty", "", true)]
    [InlineData("[]", "is_empty", "", true)]
    [InlineData("x", "is_not_empty", "", true)]
    [InlineData("a", "not_equals", "b", true)]
    public void Evaluates_operators(string left, string op, string right, bool expected) =>
        Assert.Equal(expected, ConditionNode.Evaluate(left, op, right));

    [Fact]
    public void Unknown_operator_throws() =>
        Assert.Throws<InvalidOperationException>(() => ConditionNode.Evaluate("a", "matches", "b"));
}
