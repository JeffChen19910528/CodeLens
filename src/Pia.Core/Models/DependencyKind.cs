namespace Pia.Core.Models;

/// <summary>Kind of a type-level dependency edge (Skill.md Phase 4 §1).</summary>
public enum DependencyKind
{
    ConstructorInjection,
    FieldDependency,
    PropertyDependency,
    ParameterDependency,
    InterfaceImplementation,
    Inheritance,
    ObjectCreation,
    MethodInvocation,
}
