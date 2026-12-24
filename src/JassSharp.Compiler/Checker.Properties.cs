using JassSharp.Syntax;

namespace JassSharp;

public static partial class Checker
{
    private sealed partial class Analyzer
    {
        private bool _inConstructor;
        private readonly HashSet<string> _propertyNames = new(StringComparer.Ordinal);

        private void CheckPropertyBodies(ClassDecl cls)
        {
            foreach (var field in cls.Fields)
            {
                if (field.Property is not { } property) continue;
                if (TryGetClassMethod(_currentClass!, field.Name, out _))
                    Add(property.Line, property.Col, "error", $"свойство {cls.Name}.{field.Name} конфликтует с методом");
                if (property.Getter is { } getter)
                {
                    CheckFunction(new FnDecl(field.Type, field.Name, [], getter), _currentClass);
                    if (!DefinitelyReturns(getter))
                        Add(property.Line, property.Col, "error", $"get {field.Name} должен возвращать значение на всех путях выполнения");
                }
                if (property.Setter is { } setter)
                    CheckFunction(new FnDecl("void", field.Name, [new ParamDecl(field.Type, "value")], setter), _currentClass);
            }
        }

        private IEnumerable<(string Owner, FieldDecl Field)> InterfaceProperties(string identity)
        {
            foreach (var (ns, contract) in InterfaceHierarchy(identity))
                foreach (var field in contract.Properties)
                    yield return (GetTypeIdentity(ns, contract.Name), field);
        }

        private string PropertyType(string owner, FieldDecl field) =>
            ResolveSignatureType(field.Type, _interfaceNamespaces.GetValueOrDefault(owner) ?? _classNamespaces[owner]);

        private bool FindProperty(string? type, string name, out string owner, out FieldDecl field)
        {
            owner = "";
            field = null!;
            if (type is null || !_propertyNames.Contains(name)) return false;
            if (_interfaces.Contains(type))
            {
                foreach (var entry in InterfaceProperties(type))
                {
                    if (entry.Field.Name != name) continue;
                    owner = entry.Owner;
                    field = entry.Field;
                    return true;
                }
                return false;
            }
            var visited = new HashSet<string>(StringComparer.Ordinal);
            type = GenericTypes.Definition(type);
            while (type is not null && visited.Add(type) && _classDeclarations.TryGetValue(type, out var cls))
            {
                if (cls.Fields.FirstOrDefault(f => f.Name == name) is { } found)
                {
                    if (found.Property is null) return false;
                    owner = type;
                    field = found;
                    return true;
                }
                type = _classBaseTypes.GetValueOrDefault(type);
            }
            return false;
        }

        private void CheckPropertyWrite(Expr target)
        {
            string? type;
            string name;
            switch (target)
            {
                case NameExpr id when _propertyNames.Contains(id.Name) && !TryLookup(id.Name, out _):
                    type = _currentClass;
                    name = id.Name;
                    break;
                case MemberExpr member when _propertyNames.Contains(member.Name):
                    type = InferType(member.Object);
                    name = member.Name;
                    break;
                default: return;
            }
            if (!FindProperty(type, name, out var owner, out var field)) return;
            var property = field.Property!;
            bool initialization = _inConstructor && owner == _currentClass && property.Getter is null &&
                target is NameExpr or MemberExpr { Object: ThisExpr };
            if (!property.HasSetter && !initialization)
                Add(target.Line, target.Col, "error", $"свойство {name} доступно только для чтения");
            else if (property.PrivateSetter && _currentClass != owner)
                Add(target.Line, target.Col, "error", $"свойство {name} имеет private set");
        }

        private void CheckPropertyContracts(string identity, InterfaceDecl contract, HashSet<string> methods)
        {
            var eventNames = GetInterfaceEvents(identity).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var group in InterfaceProperties(identity).GroupBy(p => p.Field.Name))
            {
                if (eventNames.Contains(group.Key) || methods.Contains(group.Key) ||
                    contract.Properties.Count(p => p.Name == group.Key) > 1 ||
                    group.Select(p => (PropertyType(p.Owner, p.Field), p.Field.Property!.HasSetter)).Distinct().Count() > 1)
                    Add(1, 1, "error", $"interface {contract.Name} has conflicting property {group.Key}");
            }
        }

        private void CheckPropertyImplementation(string identity, string contract)
        {
            foreach (var (owner, required) in InterfaceProperties(contract))
            {
                if (!FindProperty(identity, required.Name, out var declaring, out var field) ||
                    PropertyType(owner, required) != PropertyType(declaring, field) ||
                    (required.Property!.HasSetter && field.Property is not { HasSetter: true, PrivateSetter: false }))
                    Add(1, 1, "error", $"class {identity} must implement property {owner}.{required.Name}");
            }
        }
    }
}
