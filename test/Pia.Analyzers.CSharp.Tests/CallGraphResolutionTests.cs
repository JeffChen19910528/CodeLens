using Pia.Core.Models;
using Xunit;

namespace Pia.Analyzers.CSharp.Tests;

/// <summary>
/// Covers requirements 9 and 12: method invocation detection and cross-file semantic resolution,
/// using the exact call chain from the Phase 2 spec:
/// OrderController.CreateOrder() -> OrderService.CreateOrder() -> OrderRepository.Insert()
/// spread across four files, plus constructor-call resolution.
/// </summary>
public class CallGraphResolutionTests
{
    private static readonly Dictionary<string, string> CallChainSources = new()
    {
        ["IOrderRepository.cs"] = """
            namespace Sample;
            public interface IOrderRepository
            {
                void Insert(int orderId);
            }
            """,
        ["OrderRepository.cs"] = """
            namespace Sample;
            public class OrderRepository : IOrderRepository
            {
                public void Insert(int orderId)
                {
                }
            }
            """,
        ["OrderService.cs"] = """
            namespace Sample;
            public class OrderService
            {
                private readonly IOrderRepository _repository;

                public OrderService(IOrderRepository repository)
                {
                    _repository = repository;
                }

                public void CreateOrder(int orderId)
                {
                    _repository.Insert(orderId);
                }
            }
            """,
        ["OrderController.cs"] = """
            namespace Sample;
            public class OrderController
            {
                private readonly OrderService _service;

                public OrderController(OrderService service)
                {
                    _service = service;
                }

                public void CreateOrder(int orderId)
                {
                    _service.CreateOrder(orderId);
                }
            }
            """,
        ["Bootstrap.cs"] = """
            namespace Sample;
            public class Bootstrap
            {
                public OrderController Build()
                {
                    var repository = new OrderRepository();
                    var service = new OrderService(repository);
                    return new OrderController(service);
                }
            }
            """,
    };

    [Fact]
    public void DirectInstanceMethodCall_IsDetectedAndResolvedAcrossFiles()
    {
        var result = CSharpAnalyzer.AnalyzeSources(CallChainSources);

        var controllerCreateOrder = Assert.Single(result.Methods,
            m => m.Name == "CreateOrder" && m.ContainingTypeId == "Sample.OrderController");
        var serviceCreateOrder = Assert.Single(result.Methods,
            m => m.Name == "CreateOrder" && m.ContainingTypeId == "Sample.OrderService");

        var controllerToService = Assert.Single(result.Invocations,
            i => i.CallerMethodId == controllerCreateOrder.Id && i.TargetDisplayName == "CreateOrder");

        Assert.Equal(InvocationKind.InstanceMethod, controllerToService.Kind);
        Assert.Equal(serviceCreateOrder.Id, controllerToService.TargetMethodId);
    }

    [Fact]
    public void InterfaceTypedFieldCall_ResolvesToInterfaceMethod()
    {
        var result = CSharpAnalyzer.AnalyzeSources(CallChainSources);

        var serviceCreateOrder = Assert.Single(result.Methods,
            m => m.Name == "CreateOrder" && m.ContainingTypeId == "Sample.OrderService");
        var repositoryInsertOnInterface = Assert.Single(result.Methods,
            m => m.Name == "Insert" && m.ContainingTypeId == "Sample.IOrderRepository");

        // _repository is declared as IOrderRepository, so Roslyn binds the call to the
        // interface member, not the concrete OrderRepository.Insert implementation.
        var serviceToRepository = Assert.Single(result.Invocations,
            i => i.CallerMethodId == serviceCreateOrder.Id && i.TargetDisplayName == "Insert");

        Assert.Equal(InvocationKind.InterfaceMethod, serviceToRepository.Kind);
        Assert.Equal(repositoryInsertOnInterface.Id, serviceToRepository.TargetMethodId);
    }

    [Fact]
    public void ConstructorCalls_AreDetectedAndResolved()
    {
        var result = CSharpAnalyzer.AnalyzeSources(CallChainSources);

        var serviceConstructor = Assert.Single(result.Methods,
            m => m.IsConstructor && m.ContainingTypeId == "Sample.OrderService");

        var constructorCalls = result.Invocations.Where(i => i.Kind == InvocationKind.Constructor).ToList();

        Assert.Contains(constructorCalls, i => i.TargetDisplayName == "OrderRepository");
        Assert.Contains(constructorCalls, i => i.TargetDisplayName == "OrderController");

        var serviceCreation = Assert.Single(constructorCalls, i => i.TargetDisplayName == "OrderService");
        Assert.Equal(serviceConstructor.Id, serviceCreation.TargetMethodId);
    }

    [Fact]
    public void UnresolvableCall_IsRecordedAsUnknown_NotDropped()
    {
        var result = CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string>
        {
            ["Order.cs"] = """
                namespace Sample;
                public class Order
                {
                    public void Create()
                    {
                        SomeUndeclaredHelper.DoSomething();
                    }
                }
                """,
        });

        var invocation = Assert.Single(result.Invocations);
        Assert.Equal(InvocationKind.Unknown, invocation.Kind);
        Assert.Null(invocation.TargetMethodId);
        Assert.Equal("DoSomething", invocation.TargetDisplayName);
    }

    [Fact]
    public void StaticMethodCall_IsDetected()
    {
        var result = CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string>
        {
            ["Order.cs"] = """
                namespace Sample;
                public static class OrderFactory
                {
                    public static Order Create()
                    {
                        return null!;
                    }
                }
                public class Order
                {
                    public void Build()
                    {
                        OrderFactory.Create();
                    }
                }
                """,
        });

        var invocation = Assert.Single(result.Invocations, i => i.TargetDisplayName == "Create");
        Assert.Equal(InvocationKind.StaticMethod, invocation.Kind);
        Assert.NotNull(invocation.TargetMethodId);
    }
}
