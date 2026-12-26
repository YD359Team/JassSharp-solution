using JassSharp.Syntax;
using static JassSharp.Syntax.GenericTypes;

namespace JassSharp;

public static partial class Checker
{
    private sealed partial class Analyzer
    {
        private bool _hasReadOnlyStructs;

        private bool IsReadOnlyStruct(string? type) =>
            _hasReadOnlyStructs && type is not null && _classDeclarations.TryGetValue(ResolveQualifiedUserType(type), out var cls) &&
            cls.IsReadOnlyStruct;

        private void ValidateReadOnlyStruct(ClassDecl cls, List<string> bases)
        {
            if (bases.Count != 0)
                Add(1, 1, "error", $"readonly struct {cls.Name} может реализовывать только интерфейсы");
            if (cls.TypeParameters.Count != 0)
                Add(1, 1, "error", $"обобщённый readonly struct {cls.Name} пока не поддерживается");
            foreach (var field in cls.Fields)
            {
                if (field.IsEvent)
                    Add(1, 1, "error", $"readonly struct {cls.Name} не может содержать событие {field.Name}");
                if (field.Property is { HasSetter: true } property)
                    Add(property.Line, property.Col, "error", $"readonly struct: у {field.Name} не может быть set");
            }
            if (cls.Methods.Any(m => m.Operator is "==" or "!=" || m.Name == "__eq"))
                Add(1, 1, "error", $"readonly struct {cls.Name} уже определяет равенство по полям");
        }

        // Lua table keys use raw identity and never invoke __eq.
        private void CheckStructDictionaryKey(string type, int line, int col)
        {
            if (!_hasReadOnlyStructs || !TryGetGenericArguments(StripArrayRanks(type), out var name, out var args)) return;
            if (name == "Dictionary" && args.Count == 2 && IsReadOnlyStruct(args[0]))
                Add(line, col, "error", "readonly struct пока нельзя использовать как ключ Dictionary");
            foreach (var arg in args) CheckStructDictionaryKey(arg, line, col);
        }
    }
}
