using Pia.Core.Models;
using Xunit;

namespace Pia.Analyzers.CSharp.Tests;

/// <summary>Covers requirements 1-8, 10, 11 from the Phase 2 spec: individual declaration kinds, evidence, multi-file.</summary>
public class DeclarationDiscoveryTests
{
    [Fact]
    public void Class_IsDiscovered()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
            }
            """);

        var type = Assert.Single(result.Types);
        Assert.Equal("Order", type.Name);
        Assert.Equal(TypeKind.Class, type.Kind);
        Assert.Equal("Sample", type.Namespace);
    }

    [Fact]
    public void Interface_IsDiscovered()
    {
        var result = Analyze("""
            namespace Sample;
            public interface IOrderRepository
            {
                void Insert(int orderId);
            }
            """);

        var type = Assert.Single(result.Types);
        Assert.Equal("IOrderRepository", type.Name);
        Assert.Equal(TypeKind.Interface, type.Kind);
    }

    [Fact]
    public void Struct_And_Enum_AreDiscovered()
    {
        var result = Analyze("""
            namespace Sample;
            public struct Money
            {
                public int Amount;
            }
            public enum OrderStatus
            {
                Pending,
                Completed,
            }
            """);

        Assert.Contains(result.Types, t => t.Name == "Money" && t.Kind == TypeKind.Struct);
        Assert.Contains(result.Types, t => t.Name == "OrderStatus" && t.Kind == TypeKind.Enum);
    }

    [Fact]
    public void Method_IsDiscovered()
    {
        var result = Analyze("""
            namespace Sample;
            public class Calculator
            {
                public int Add(int a, int b)
                {
                    return a + b;
                }
            }
            """);

        var method = Assert.Single(result.Methods);
        Assert.Equal("Add", method.Name);
        Assert.False(method.IsConstructor);
    }

    [Fact]
    public void Method_Parameters_And_ReturnType_AreCaptured()
    {
        var result = Analyze("""
            namespace Sample;
            public class Calculator
            {
                public int Add(int a, int b)
                {
                    return a + b;
                }
            }
            """);

        var method = Assert.Single(result.Methods);
        Assert.Equal("int", method.ReturnType);
        Assert.Equal(2, method.Parameters.Count);
        Assert.Equal(new ParameterInfo("a", "int"), method.Parameters[0]);
        Assert.Equal(new ParameterInfo("b", "int"), method.Parameters[1]);
    }

    [Fact]
    public void Constructor_IsDiscoveredAndFlagged()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
                public Order(int id)
                {
                }
            }
            """);

        var ctor = Assert.Single(result.Methods);
        Assert.True(ctor.IsConstructor);
        Assert.Null(ctor.ReturnType);
        Assert.Single(ctor.Parameters);
    }

    [Fact]
    public void Property_IsDiscovered_WithGetterAndSetter()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
                public int Amount { get; set; }
                public int ReadOnlyAmount { get; }
            }
            """);

        var amount = Assert.Single(result.Properties, p => p.Name == "Amount");
        Assert.True(amount.HasGetter);
        Assert.True(amount.HasSetter);

        var readOnly = Assert.Single(result.Properties, p => p.Name == "ReadOnlyAmount");
        Assert.True(readOnly.HasGetter);
        Assert.False(readOnly.HasSetter);
    }

    [Fact]
    public void Field_IsDiscovered()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
                private readonly int _id;
                private int _quantity, _reserved;
            }
            """);

        Assert.Contains(result.Fields, f => f.Name == "_id" && f.Modifiers.Contains("private"));
        Assert.Contains(result.Fields, f => f.Name == "_quantity");
        Assert.Contains(result.Fields, f => f.Name == "_reserved");
    }

    [Fact]
    public void Inheritance_IsCaptured()
    {
        var result = Analyze("""
            namespace Sample;
            public class Shape
            {
            }
            public class Circle : Shape
            {
            }
            """);

        var circle = Assert.Single(result.Types, t => t.Name == "Circle");
        Assert.Equal("Sample.Shape", circle.BaseType);
    }

    [Fact]
    public void InterfaceImplementation_IsCaptured()
    {
        var result = Analyze("""
            namespace Sample;
            public interface IShape
            {
            }
            public class Circle : IShape
            {
            }
            """);

        var circle = Assert.Single(result.Types, t => t.Name == "Circle");
        Assert.Contains("Sample.IShape", circle.Interfaces);
    }

    [Fact]
    public void AsyncMethod_IsDetected()
    {
        var result = Analyze("""
            using System.Threading.Tasks;
            namespace Sample;
            public class OrderService
            {
                public async Task ProcessAsync()
                {
                    await Task.Delay(1);
                }
            }
            """);

        var method = Assert.Single(result.Methods, m => m.Name == "ProcessAsync");
        Assert.True(method.IsAsync);
        Assert.Contains("async", method.Modifiers);
    }

    [Fact]
    public void SourceEvidence_CapturesFileAndLineNumbers()
    {
        const string source = """
            namespace Sample;

            public class Order
            {
                public void Create()
                {
                }
            }
            """;

        var result = CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string> { ["Order.cs"] = source });

        var type = Assert.Single(result.Types);
        Assert.Equal("Order.cs", type.Evidence.FilePath);
        Assert.Equal(3, type.Evidence.StartLine);
        Assert.Equal(8, type.Evidence.EndLine);
        Assert.NotNull(type.Evidence.StartColumn);
        Assert.NotNull(type.Evidence.EndColumn);

        var method = Assert.Single(result.Methods);
        Assert.Equal("Order.cs", method.Evidence.FilePath);
        Assert.Equal(5, method.Evidence.StartLine);
    }

    [Fact]
    public void SameNamedMethodsOnDifferentTypes_GetDistinctIds()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
                public void Save() { }
            }
            public class Customer
            {
                public void Save() { }
            }
            """);

        var ids = result.Methods.Select(m => m.Id).Distinct().ToList();
        Assert.Equal(2, ids.Count);
        Assert.Contains(ids, id => id.Contains("Order"));
        Assert.Contains(ids, id => id.Contains("Customer"));
    }

    [Fact]
    public void MethodId_IsQualifiedByContainingType_NotJustMemberName()
    {
        var result = Analyze("""
            namespace Sample;
            public class Order
            {
                public void Save() { }
            }
            """);

        var method = Assert.Single(result.Methods);
        Assert.Equal("Sample.Order.Save()", method.Id);
    }

    [Fact]
    public void MultipleFiles_AreAllAnalyzed()
    {
        var sources = new Dictionary<string, string>
        {
            ["Order.cs"] = """
                namespace Sample;
                public class Order
                {
                }
                """,
            ["Customer.cs"] = """
                namespace Sample;
                public class Customer
                {
                }
                """,
        };

        var result = CSharpAnalyzer.AnalyzeSources(sources);

        Assert.Equal(2, result.Types.Count);
        Assert.Contains(result.Types, t => t.Name == "Order" && t.Evidence.FilePath == "Order.cs");
        Assert.Contains(result.Types, t => t.Name == "Customer" && t.Evidence.FilePath == "Customer.cs");
    }

    private static CodeAnalysisResult Analyze(string source) =>
        CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string> { ["Test.cs"] = source });
}
