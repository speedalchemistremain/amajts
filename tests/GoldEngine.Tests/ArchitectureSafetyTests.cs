// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Reflection;
using GoldEngine.Core;
using GoldEngine.Costurada;
using GoldEngine.Execution;
using GoldEngine.Fimathe;
using GoldEngine.MT5;
using GoldEngine.MarketData;
using GoldEngine.Backtesting;
using GoldEngine.PositionManager;
using GoldEngine.Risk;
using GoldEngine.Strategy;
using GoldEngine.Accounting;

namespace GoldEngine.Tests;

public sealed class ArchitectureSafetyTests
{
    private static readonly string[] ForbiddenOrderMethods =
    [
        "RegisterOrder",
        "SendOrder",
        "SubmitOrder",
        "PlaceOrder",
        "CancelOrder",
        "ModifyOrder",
        "ReplaceOrder"
    ];

    private static Assembly[] ProductionAssemblies() =>
    [
        typeof(Candle).Assembly,
        typeof(CandleValidation).Assembly,
        typeof(FimatheAnalyzer).Assembly,
        typeof(CosturadaEngine).Assembly,
        typeof(StrategyDecisionService).Assembly,
        typeof(RiskGuard).Assembly,
        typeof(SimulationExecutor).Assembly,
        typeof(SimulatedTradeCalculator).Assembly,
        typeof(FinancialBacktestRunner).Assembly,
        typeof(PositionRules).Assembly,
        typeof(IReadOnlyMt5Adapter).Assembly,
        Assembly.Load("GoldEngine.Session"),
        Assembly.Load("GoldEngine.Dashboard"),
        Assembly.Load("GoldEngine.Tools.TickExport")
    ];

    [Fact]
    public void NoPublicApiExposesLiveOrderSubmissionOrManagementMethods()
    {
        var violations = ProductionAssemblies()
            .SelectMany(assembly => assembly.GetExportedTypes())
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(method => ForbiddenOrderMethods.Contains(method.Name, StringComparer.OrdinalIgnoreCase))
            .Select(method => $"{method.DeclaringType?.FullName}.{method.Name}")
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void NoStockSharpTransactionTypesAreDeclaredOrExposed()
    {
        var violations = ProductionAssemblies()
            .SelectMany(assembly => assembly.GetTypes().Concat(GetPublicApiTypes(assembly).SelectMany(ExpandType)))
            .Where(IsStockSharpTransactionType)
            .Select(type => type.FullName)
            .Distinct()
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Mt5AssemblyDoesNotReferenceStockSharpConnectorPackages()
    {
        var references = typeof(IReadOnlyMt5Adapter).Assembly
            .GetReferencedAssemblies()
            .Where(reference => reference.Name?.StartsWith("StockSharp", StringComparison.Ordinal) == true)
            .Select(reference => reference.FullName)
            .ToArray();

        Assert.Empty(references);
    }

    [Fact]
    public void FimatheCosturadaAndStrategyDoNotDependOnIndicatorTypes()
    {
        var protectedAssemblies = new[]
        {
            typeof(FimatheAnalyzer).Assembly,
            typeof(CosturadaEngine).Assembly,
            typeof(StrategyDecisionService).Assembly
        };

        var typeViolations = protectedAssemblies
            .SelectMany(assembly => assembly.GetTypes().Concat(GetPublicApiTypes(assembly).SelectMany(ExpandType)))
            .Where(IsIndicatorType)
            .Select(type => type.FullName);
        var packageViolations = protectedAssemblies
            .SelectMany(assembly => assembly.GetReferencedAssemblies())
            .Where(reference => reference.Name?.Contains("Indicator", StringComparison.OrdinalIgnoreCase) == true)
            .Select(reference => reference.FullName);
        var violations = typeViolations.Concat(packageViolations)
            .Distinct()
            .ToArray();

        Assert.Empty(violations);
    }

    private static IEnumerable<Type> GetPublicApiTypes(Assembly assembly)
    {
        foreach (var type in assembly.GetExportedTypes())
        {
            yield return type;

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                yield return method.ReturnType;
                foreach (var parameter in method.GetParameters())
                    yield return parameter.ParameterType;
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                yield return property.PropertyType;

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                yield return field.FieldType;
        }
    }

    private static IEnumerable<Type> ExpandType(Type type)
    {
        yield return type;

        if (type.HasElementType && type.GetElementType() is { } elementType)
        {
            foreach (var nested in ExpandType(elementType))
                yield return nested;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                foreach (var nested in ExpandType(argument))
                    yield return nested;
            }
        }
    }

    private static bool IsStockSharpTransactionType(Type type)
    {
        var ns = type.Namespace ?? string.Empty;
        if (!ns.StartsWith("StockSharp", StringComparison.Ordinal))
            return false;

        var name = type.Name;
        return name.Contains("Order", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Transaction", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Execution", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsIndicatorType(Type type)
    {
        var ns = type.Namespace ?? string.Empty;
        return type.Name.Contains("Indicator", StringComparison.OrdinalIgnoreCase)
            || ns.Contains(".Indicators", StringComparison.OrdinalIgnoreCase);
    }
}
