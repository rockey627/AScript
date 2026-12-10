using AScript.Functions;
using AScript.Operators;
using AScript.TokenHandlers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AScript.Lang.CSharp
{
	public class CSharpLang : ScriptLang
	{
		public static readonly CSharpLang Instance = new CSharpLang();

		protected CSharpLang()
		{
			// 类型
			AddType("void", typeof(void));    // 用于定义无返回值的函数
			AddType("var", typeof(object));     // 用于定义变量，类型取决于变量的值类型
			AddType("object", typeof(object));
			AddType("char", typeof(char));
			AddType("byte", typeof(byte));
			AddType("short", typeof(short));
			AddType("int", typeof(int));
			AddType("uint", typeof(uint));
			AddType("long", typeof(long));
			AddType("ulong", typeof(ulong));
			AddType("float", typeof(float));
			AddType("double", typeof(double));
			AddType("decimal", typeof(decimal));
			AddType("bool", typeof(bool));
			AddType("string", typeof(string));
			AddType("IList<>", typeof(IList<>));
			AddType("List<>", typeof(List<>));
			AddType("HashSet<>", typeof(HashSet<>));
			AddType("IDictionary<,>", typeof(IDictionary<,>));
			AddType("Dictionary<,>", typeof(Dictionary<,>));
			AddType(typeof(DateTime));
			AddType(typeof(TimeSpan));
			AddType(typeof(IList));
			AddType(typeof(Array));
			AddType(typeof(IDictionary));
			AddType(typeof(IEnumerable));
			//AddType(typeof(Type));
			//AddType(typeof(Assembly));
			//AddType(typeof(MethodInfo));
			//AddType(typeof(PropertyInfo));
			//AddType(typeof(FieldInfo));
			AddType(typeof(Version));
			AddType(typeof(Delegate));
			AddType(typeof(Console));
			AddType(typeof(Math));
			//AddType(typeof(File));
			//AddType(typeof(Directory));
			//AddType(typeof(FileInfo));
			//AddType(typeof(DirectoryInfo));
			//AddType(typeof(Path));
			AddType(typeof(Convert));
			AddType(typeof(Guid));
			AddType(typeof(EventArgs));
			AddType(typeof(ExpandoObject));
			AddType(typeof(Task));
			AddType(typeof(Thread));
			AddType<Exception>();
			AddType<ArgumentException>();
			AddType<ArgumentNullException>();
			AddType<FormatException>();
			AddType<InvalidOperationException>();

			AddFunc("=", AssignOperator.Instance);
			AddFunc("+=", PlusAssignOperator.Instance);
			AddFunc("-=", SubtractAssignOperator.Instance);
			AddFunc("*=", MultiplyAssignOperator.Instance);
			AddFunc("**=", PowerAssignOperator.Instance);
			AddFunc("/=", DivideAssignOperator.Instance);
			AddFunc("%=", ModuloAssignOperator.Instance);
			AddFunc("^=", XOrAssignOperator.Instance);
			AddFunc("&=", AndAssignOperator.Instance);
			AddFunc("|=", OrAssignOperator.Instance);
			AddFunc("?=", QuestionAssignOperator.Instance);
			AddFunc(">>=", RightShiftAssignOperator.Instance);
			AddFunc("<<=", LeftShiftAssignOperator.Instance);
			AddFunc("??", QuestionQuestionOperator.Instance);
			AddFunc("?", QuestionIIFOperator.Instance);
			AddFunc("+", PlusOperator.Instance);
			AddFunc("-", SubtractOperator.Instance);
			AddFunc("*", MultiplyOperator.Instance);
			AddFunc("**", PowerOperator.Instance);
			AddFunc("/", DivideOperator.Instance);
			AddFunc("%", ModuloOperator.Instance);
			AddFunc("&", AndOperator.Instance);
			AddFunc("|", OrOperator.Instance);
			AddFunc("^", XOrOperator.Instance);
			AddFunc("~", NotOperator.Instance);
			AddFunc("<<", LeftShiftOperator.Instance);
			AddFunc(">>", RightShiftOperator.Instance);
			AddFunc("++", IncrementAssignOperator.Instance);
			AddFunc("--", DecrementAssignOperator.Instance);
			AddFunc("!", BoolNotOperator.Instance);
			AddFunc("<", LessThanOperator.Instance);
			AddFunc(">", GreaterThanOperator.Instance);
			AddFunc(">=", GreaterThanOrEqualOperator.Instance);
			AddFunc("<=", LessThanOrEqualOperator.Instance);
			AddFunc("==", EqualOperator.Instance);
			AddFunc("!=", NotEqualOperator.Instance);
			AddFunc("&&", AndAlsoOperator.Instance);
			AddFunc("||", OrElseOperator.Instance);
			AddFunc(".", DotOperator.Instance);
			AddFunc("?.", new DotOperator(true));
			AddFunc("[]", IndexOperator.Instance);
			AddFunc("[:]", IndexStartEndOperator.Instance);

			AddFunc("&", PointerAddressOperator.Instance);
			AddFunc("*", PointerDataOperator.Instance);
			AddFunc("**", PointerData2Operator.Instance);

			// Convert方法，调用示例：'12'.ToInt32()
			AddFunc(typeof(Convert));
			// IEnumerable<T>扩展方法
			AddFunc(typeof(System.Linq.Enumerable));
			// IQueryable<T>扩展方法
			AddFunc(typeof(System.Linq.Queryable), method => !method.IsGenericMethod && method.Name == "AsQueryable" ? null : method.Name);

			// 自定函数的Invoke方法
			AddFunc("Invoke", CustomFunctionEvaluator.Instance);
			// 内置eval函数
			AddFunc("eval", EvalFunction.Instance);
			// 类型转换
			AddFunc("as", new ConvertFunction(1));
			AddFunc(ConvertFunction.FORCE_NAME, new ConvertFunction(0));
			AddFunc("await", AwaitFunction.Instance);

			AddTokenHandler("??", LazyTokenHandler.Instance);
			AddTokenHandler("?=", LazyTokenHandler.Instance);
			AddTokenHandler("||", LazyTokenHandler.Instance);
			AddTokenHandler("&&", LazyTokenHandler.Instance);
			AddTokenHandler("?", QuestionIIFTokenHandler.Instance);
			AddTokenHandler("[", new BracketTokenHandler(typeof(List<>)));
			AddTokenHandler("null", NullTokenHandler.Instance);
			AddTokenHandler("new", NewTokenHandler.Instance);
			AddTokenHandler("var", VarTokenHandler.Instance);
			AddTokenHandler("readonly", ReadOnlyTokenHandler.Instance);
			AddTokenHandler("const", new ReadOnlyTokenHandler(Modifiers.CONST));
			AddTokenHandler("if", IfTokenHandler.Instance);
			AddTokenHandler("else", IfTokenHandler.Instance);
			//AddTokenHandler("switch", SwitchTokenHandler.Instance);
			AddTokenHandler("case", CaseWhenTokenHandler.Instance);
			AddTokenHandler("for", ForTokenHandler.Instance);
			AddTokenHandler("while", WhileTokenHandler.Instance);
			AddTokenHandler("do", DoTokenHandler.Instance);
			AddTokenHandler("foreach", ForeachTokenHandler.Instance);
			AddTokenHandler("true", BoolTokenHandler.Instance);
			AddTokenHandler("false", BoolTokenHandler.Instance);
			AddTokenHandler("return", ReturnTokenHandler.Instance);
			AddTokenHandler("break", BreakTokenHandler.Instance);
			AddTokenHandler("continue", ContinueTokenHandler.Instance);
			AddTokenHandler("$", StringInterpolationTokenHandler.Instance);
			AddTokenHandler("static", StaticTokenHandler.Instance);
			AddTokenHandler("as", new OperatorTokenHandler("??"));
			AddTokenHandler("from", FromTokenHandler.Instance);
			AddTokenHandler("await", AwaitTokenHandler.Instance);
			AddTokenHandler("throw", ThrowTokenHandler.Instance);
			AddTokenHandler("try", TryTokenHandler.Instance);
			AddTokenHandler("@@CancellationToken", CancellationTokenHandler.Instance);
			AddTokenHandler("unsafe", IgnoreTokenHandler.Instance);
		}
	}
}
