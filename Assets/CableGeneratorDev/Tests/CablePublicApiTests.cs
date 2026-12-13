#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;

namespace TokageWorks
{
    /// <summary>
    /// 公開している型とメンバーの一覧を、記録（Golden/public-api.txt）と比べる。
    /// 使う人のスクリプトが呼べるもの（public）と、保存される enum の番号が、コードの整理で消えたり変わったりしていないことを確かめる。
    /// 足すのは自由（記録に無い行があっても落ちない）。消す・変えるときは、互換を確かめてから CABLE_GOLDEN_RECORD=1 で記録し直す。
    /// </summary>
    public class CablePublicApiTests
    {
        private const string FILE = "Golden/public-api.txt";

        private static string FilePath => CableGolden.TestsFolder + "/" + FILE;

        [Test]
        public void PublicApi_KeepsEverythingThatWasThere()
        {
            List<string> now = Describe(typeof(CableData).Assembly);
            if (CableGolden.Recording)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, string.Join("\n", now) + "\n", new UTF8Encoding(false));
                return;
            }
            Assert.IsTrue(File.Exists(FilePath), "記録が無い（CABLE_GOLDEN_RECORD=1 で記録する）");
            var have = new HashSet<string>(now);
            var missing = new List<string>();
            foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                if (line.Length > 0 && !have.Contains(line)) missing.Add(line);
            }
            Assert.IsEmpty(missing, "公開していたものが消えた・変わった（" + missing.Count + " 件）:\n" + string.Join("\n", missing.Take(40)));
        }

        // 保存される enum は、番号も名前も変えない（アセットには番号で、設定とマテリアル名には名前で残る）。
        // 上のテストでも見ているが、理由が分かるように、型を名指しで確かめる
        [Test]
        public void SavedEnums_AreInTheRecord()
        {
            if (CableGolden.Recording) return;
            string text = File.ReadAllText(FilePath, Encoding.UTF8);
            foreach (Type type in new[] { typeof(CableConnectorType), typeof(CableConnectorColor), typeof(CableColor), typeof(CableFastenerType), typeof(CableFastenerColor), typeof(CableMaterialKind) })
            {
                foreach (object value in Enum.GetValues(type))
                {
                    string line = "enum " + type.FullName + "." + value + " = " + Convert.ToInt64(value);
                    StringAssert.Contains(line + "\n", text.Replace("\r\n", "\n"), "記録に無い（足した値なら、記録し直す）");
                }
            }
        }

        private static List<string> Describe(Assembly assembly)
        {
            var lines = new List<string>();
            foreach (Type type in assembly.GetTypes())
            {
                if (!IsVisible(type)) continue;
                string kind = type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" : typeof(Delegate).IsAssignableFrom(type) ? "delegate" : "class";
                lines.Add("type " + kind + " " + type.FullName + (type.BaseType != null && type.BaseType != typeof(object) && !type.IsEnum && !type.IsValueType ? " : " + Name(type.BaseType) : ""));
                if (type.IsEnum)
                {
                    foreach (object value in Enum.GetValues(type)) lines.Add("enum " + type.FullName + "." + value + " = " + Convert.ToInt64(value));
                    continue;
                }
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (FieldInfo f in type.GetFields(flags))
                {
                    string modifier = f.IsLiteral ? "const " : f.IsStatic ? "static " : "";
                    // 定数は値も記録する（文の定数は、文言を直すたびに変わるので、ASCII のものだけ）
                    string value = f.IsLiteral ? Convert.ToString(f.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture) : null;
                    value = value != null && value.All(c => c >= ' ' && c < 127) ? " = " + value : "";
                    lines.Add("field " + type.FullName + "." + f.Name + " : " + modifier + Name(f.FieldType) + value);
                }
                foreach (PropertyInfo p in type.GetProperties(flags))
                {
                    bool isStatic = (p.GetGetMethod() ?? p.GetSetMethod()).IsStatic;
                    lines.Add("property " + type.FullName + "." + p.Name + " : " + (isStatic ? "static " : "") + Name(p.PropertyType)
                              + " {" + (p.GetGetMethod() != null ? " get" : "") + (p.GetSetMethod() != null ? " set" : "") + " }");
                }
                foreach (EventInfo e in type.GetEvents(flags)) lines.Add("event " + type.FullName + "." + e.Name + " : " + Name(e.EventHandlerType));
                foreach (ConstructorInfo c in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    lines.Add("ctor " + type.FullName + "(" + Parameters(c.GetParameters()) + ")");
                }
                foreach (MethodInfo m in type.GetMethods(flags))
                {
                    if (m.IsSpecialName) continue;
                    lines.Add("method " + type.FullName + "." + m.Name + "(" + Parameters(m.GetParameters()) + ") : " + (m.IsStatic ? "static " : "") + Name(m.ReturnType));
                }
            }
            lines.Sort(StringComparer.Ordinal);
            return lines;
        }

        private static bool IsVisible(Type type)
        {
            if (type.Namespace != "TokageWorks") return false;
            for (Type t = type; t != null; t = t.DeclaringType)
            {
                if (!(t.IsPublic || t.IsNestedPublic)) return false;
            }
            return true;
        }

        private static string Parameters(ParameterInfo[] parameters)
        {
            return string.Join(", ", parameters.Select(p =>
                (p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "")
                + Name(p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType)
                + " " + p.Name
                + (p.HasDefaultValue ? " = " + (p.DefaultValue == null ? "null" : Convert.ToString(p.DefaultValue, System.Globalization.CultureInfo.InvariantCulture)) : "")));
        }

        private static string Name(Type type)
        {
            if (type.IsArray) return Name(type.GetElementType()) + "[]";
            if (type.IsGenericType)
            {
                string name = type.GetGenericTypeDefinition().FullName;
                name = name.Substring(0, name.IndexOf('`'));
                return name + "<" + string.Join(", ", type.GetGenericArguments().Select(Name)) + ">";
            }
            return type.FullName ?? type.Name;
        }
    }
}
#endif
