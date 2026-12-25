using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// <see cref="InputActionsConfiguration"/> 的纯代码生成器：只消费模板文本与动作名列表，不依赖 Inspector 状态。
    /// </summary>
    internal static class InputActionsCodeGenerator
    {
        private static readonly string[] ReservedKeywords =
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum",
            "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto",
            "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace",
            "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
            "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
            "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
            "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
        };

        /// <summary>
        /// 按模板生成强类型动作结构体源码。
        /// </summary>
        /// <param name="template">模板全文。</param>
        /// <param name="namespaceName">生成类型的命名空间。</param>
        /// <param name="className">生成结构体名称。</param>
        /// <param name="actionsGroup">动作分组名（null 按空串处理）。</param>
        /// <param name="boolActions">布尔动作名列表（null 按空列表处理）。</param>
        /// <param name="floatActions">浮点动作名列表（null 按空列表处理）。</param>
        /// <param name="vector2Actions">二维向量动作名列表（null 按空列表处理）。</param>
        /// <returns>替换模板占位符后的 C# 源码。</returns>
        /// <exception cref="ArgumentException">模板为空、命名空间/类名非法或动作名无法构成合法 C# 标识符时抛出。</exception>
        internal static string Generate(string template, string namespaceName, string className, string actionsGroup,
            string[] boolActions, string[] floatActions, string[] vector2Actions)
        {
            if (string.IsNullOrEmpty(template))
                throw new ArgumentException("模板内容不能为空。", nameof(template));
            if (!IsValidNamespace(namespaceName))
                throw new ArgumentException($"命名空间 '{namespaceName}' 不是有效的 C# 命名空间。", nameof(namespaceName));
            if (!IsValidIdentifier(className, allowKeyword: false))
                throw new ArgumentException($"类名 '{className}' 不是有效的 C# 标识符。", nameof(className));

            ValidateActionNames(boolActions, nameof(boolActions));
            ValidateActionNames(floatActions, nameof(floatActions));
            ValidateActionNames(vector2Actions, nameof(vector2Actions));

            string output = template;
            output = ReplaceToken(output, @"@\s*namespace\s*@", namespaceName);
            output = ReplaceToken(output, @"@\s*struct-name\s*@", className);
            output = ReplaceToken(output, @"@\s*actions-group\s*@", EscapeStringLiteral(actionsGroup ?? string.Empty));

            BuildBoolActions(boolActions ?? Array.Empty<string>(), out string definitionsString, out string resetString,
                out string newString, out string setValueString, out string copyValueString, out string updateString);
            output = ReplaceToken(output, @"@\s*bool-actions-definitions\s*@", definitionsString);
            output = ReplaceToken(output, @"@\s*bool-actions-reset\s*@", resetString);
            output = ReplaceToken(output, @"@\s*bool-actions-new\s*@", newString);
            output = ReplaceToken(output, @"@\s*bool-actions-setValue\s*@", setValueString);
            output = ReplaceToken(output, @"@\s*bool-actions-copyValue\s*@", copyValueString);
            output = ReplaceToken(output, @"@\s*bool-actions-update\s*@", updateString);

            BuildValueActions(floatActions ?? Array.Empty<string>(), "FloatAction", "GetFloat",
                out definitionsString, out resetString, out newString, out setValueString, out copyValueString);
            output = ReplaceToken(output, @"@\s*float-actions-definitions\s*@", definitionsString);
            output = ReplaceToken(output, @"@\s*float-actions-reset\s*@", resetString);
            output = ReplaceToken(output, @"@\s*float-actions-new\s*@", newString);
            output = ReplaceToken(output, @"@\s*float-actions-setValue\s*@", setValueString);
            output = ReplaceToken(output, @"@\s*float-actions-copyValue\s*@", copyValueString);

            BuildValueActions(vector2Actions ?? Array.Empty<string>(), "Vector2Action", "GetVector2",
                out definitionsString, out resetString, out newString, out setValueString, out copyValueString);
            output = ReplaceToken(output, @"@\s*vector2-actions-definitions\s*@", definitionsString);
            output = ReplaceToken(output, @"@\s*vector2-actions-reset\s*@", resetString);
            output = ReplaceToken(output, @"@\s*vector2-actions-new\s*@", newString);
            output = ReplaceToken(output, @"@\s*vector2-actions-setValue\s*@", setValueString);
            output = ReplaceToken(output, @"@\s*vector2-actions-copyValue\s*@", copyValueString);

            return output;
        }

        private static string ReplaceToken(string template, string pattern, string replacement)
        {
            // 将 $ 转义为 $$，保证替换文本里的 $&、$' 等不会被 Regex.Replace 当作分组引用展开
            string literalReplacement = (replacement ?? string.Empty).Replace("$", "$$");
            return Regex.Replace(template, pattern, literalReplacement);
        }

        private static void ValidateActionNames(string[] actions, string paramName)
        {
            if (actions == null) return;
            for (int i = 0; i < actions.Length; i++)
            {
                string actionName = actions[i];
                if (string.IsNullOrEmpty(actionName)) continue;

                string identifierBody = actionName.Replace(" ", "");
                // 字段声明带 @ 逐字前缀，关键字可用；其余字符必须构成合法标识符主体
                if (!IsValidIdentifier(identifierBody, allowKeyword: true))
                    throw new ArgumentException($"动作名 '{actionName}' 去空格后 '{identifierBody}' 不是有效的 C# 标识符。", paramName);
            }
        }

        private static bool IsValidIdentifier(string value, bool allowKeyword)
        {
            if (string.IsNullOrEmpty(value)) return false;
            if (!IsIdentifierStart(value[0])) return false;
            for (int i = 1; i < value.Length; i++)
            {
                if (!IsIdentifierPart(value[i])) return false;
            }
            return allowKeyword || Array.IndexOf(ReservedKeywords, value) < 0;
        }

        private static bool IsValidNamespace(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string[] segments = value.Split('.');
            for (int i = 0; i < segments.Length; i++)
            {
                if (!IsValidIdentifier(segments[i], allowKeyword: false)) return false;
            }
            return true;
        }

        private static bool IsIdentifierStart(char c) => c == '_' || char.IsLetter(c);

        private static bool IsIdentifierPart(char c) => c == '_' || char.IsLetterOrDigit(c);

        private static string EscapeStringLiteral(string value)
        {
            var builder = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    case '\0': builder.Append("\\0"); break;
                    default:
                        if (char.IsControl(c))
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            builder.Append(c);
                        break;
                }
            }
            return builder.ToString();
        }

        private static string BuildVariableName(string actionName, out string literalActionName)
        {
            literalActionName = EscapeStringLiteral(actionName);
            return "@" + actionName.Replace(" ", "");
        }

        private static void BuildBoolActions(string[] actions, out string definitions, out string reset,
            out string create, out string setValue, out string copyValue, out string update)
        {
            var definitionsBuilder = new StringBuilder();
            var resetBuilder = new StringBuilder();
            var createBuilder = new StringBuilder();
            var setValueBuilder = new StringBuilder();
            var copyValueBuilder = new StringBuilder();
            var updateBuilder = new StringBuilder();

            for (int i = 0; i < actions.Length; i++)
            {
                string actionName = actions[i];
                if (string.IsNullOrEmpty(actionName)) continue;

                string variableName = BuildVariableName(actionName, out string literalActionName);
                definitionsBuilder.Append("\t\tpublic BoolAction ").Append(variableName).Append(";\n");
                resetBuilder.Append("\t\t\t").Append(variableName).Append(".Reset();\n");
                createBuilder.Append("\t\t\t").Append(variableName).Append(" = new BoolAction();\n")
                    .Append("\t\t\t").Append(variableName).Append(".Initialize();\n\n");
                setValueBuilder.Append("\t\t\t").Append(variableName).Append(".Value = inputHandler.GetBool(\"")
                    .Append(literalActionName).Append("\", ACTIONS_GROUP);\n");
                copyValueBuilder.Append("\t\t\t").Append(variableName).Append(".Value = characterActions.")
                    .Append(variableName.Substring(1)).Append(".Value;\n");
                updateBuilder.Append("\t\t\t").Append(variableName).Append(".Update(dt);\n");
            }

            definitions = definitionsBuilder.ToString();
            reset = resetBuilder.ToString();
            create = createBuilder.ToString();
            setValue = setValueBuilder.ToString();
            copyValue = copyValueBuilder.ToString();
            update = updateBuilder.ToString();
        }

        private static void BuildValueActions(string[] actions, string structType, string readMethod,
            out string definitions, out string reset, out string create, out string setValue, out string copyValue)
        {
            var definitionsBuilder = new StringBuilder();
            var resetBuilder = new StringBuilder();
            var createBuilder = new StringBuilder();
            var setValueBuilder = new StringBuilder();
            var copyValueBuilder = new StringBuilder();

            for (int i = 0; i < actions.Length; i++)
            {
                string actionName = actions[i];
                if (string.IsNullOrEmpty(actionName)) continue;

                string variableName = BuildVariableName(actionName, out string literalActionName);
                definitionsBuilder.Append("\t\tpublic ").Append(structType).Append(' ').Append(variableName).Append(";\n");
                resetBuilder.Append("\t\t\t").Append(variableName).Append(".Reset();\n");
                createBuilder.Append("\t\t\t").Append(variableName).Append(" = new ").Append(structType).Append("();\n");
                setValueBuilder.Append("\t\t\t").Append(variableName).Append(".Value = inputHandler.").Append(readMethod)
                    .Append("(\"").Append(literalActionName).Append("\", ACTIONS_GROUP);\n");
                copyValueBuilder.Append("\t\t\t").Append(variableName).Append(".Value = characterActions.")
                    .Append(variableName.Substring(1)).Append(".Value;\n");
            }

            definitions = definitionsBuilder.ToString();
            reset = resetBuilder.ToString();
            create = createBuilder.ToString();
            setValue = setValueBuilder.ToString();
            copyValue = copyValueBuilder.ToString();
        }
    }
}
