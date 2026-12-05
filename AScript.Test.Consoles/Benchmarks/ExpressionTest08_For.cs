using System;
using System.Reflection.Emit;
using BenchmarkDotNet.Attributes;

namespace AScript.Test.Consoles.Benchmarks
{
	[MaxColumn]
	[MinColumn]
	[MemoryDiagnoser]
	public class ExpressionTest08_For
	{
		private static readonly string s1 = "int a=0; for(int i=0;i<10000;i++){a+=i;};a";
		private static readonly string s2 = "int a=0; for(int i=a;i<10000;i++){a+=i;};a";
		private static readonly string s3 = "int a=0; for(int i=0;i<n;i++){a+=i;};a";
		private static readonly string s4 = "int a=0; for(int i=0;i<arr.Length;i++){a+=i;};a";
		private static readonly string s5 = "int a=0; for(int i=0;i<list.Count;i++){a+=i;};a";
		private static readonly int r;
		private static readonly List<int> _list;

		static ExpressionTest08_For()
		{
			_list = new List<int>(10000);
			int a = 0;
			for (int i = 0; i < 10000; i++)
			{
				a += i;
				_list.Add(i);
			}
			r = a;
		}

		[Benchmark]
		public void AScript1()
		{
			var script = new AScript.Script();
			var result = (int)script.Eval(s1);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript2()
		{
			var script = new AScript.Script();
			var result = (int)script.Eval(s2);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript3()
		{
			var script = new AScript.Script();
			script.Context.SetVar("n", 10000);
			var result = (int)script.Eval(s3);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		private static readonly object[] _arr = new object[10000];

		[Benchmark]
		public void AScript4()
		{
			var script = new AScript.Script();
			script.Context.SetVar("arr", _arr);
			var result = (int)script.Eval(s4);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript5()
		{
			var script = new AScript.Script();
			script.Context.SetVar("list", _list);
			var result = (int)script.Eval(s5);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript1_Compile()
		{
			var script = new AScript.Script();
			var result = (int)script.Eval(s1, ECompileMode.All);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript2_Compile()
		{
			var script = new AScript.Script();
			var result = (int)script.Eval(s2, ECompileMode.All);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript3_Compile()
		{
			var script = new AScript.Script();
			script.Context.SetVar("n", 10000);
			var result = (int)script.Eval(s3, ECompileMode.All);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript4_Compile()
		{
			var script = new AScript.Script();
			script.Context.SetVar("arr", _arr);
			var result = (int)script.Eval(s4, ECompileMode.All);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void AScript5_Compile()
		{
			var script = new AScript.Script();
			script.Context.SetVar("list", _list);
			var result = (int)script.Eval(s5, ECompileMode.All);
			if (result != r)
			{
				throw new Exception("result error");
			}
		}

		//[Benchmark]
		//public void AScript2_Compile2()
		//{
		//	var script = new AScript.Script();
		//	script.Options.RewriteVariables = false;
		//	var result = (int)script.Eval(s_z, ECompileMode.All);
		//	if (result != r)
		//	{
		//		throw new Exception("result error");
		//	}
		//}

		//[Benchmark]
		//public void AScript3_UseCache()
		//{
		//	var script = new AScript.Script();
		//	var result = (int)script.Eval(s_z, -1);
		//	if (result != r)
		//	{
		//		throw new Exception("result error");
		//	}
		//}

		//[Benchmark]
		//public void AScript3_UseCache2()
		//{
		//	var script = new AScript.Script();
		//	script.Options.RewriteVariables = false;
		//	var result = (int)script.Eval(s_z, -1);
		//	if (result != r)
		//	{
		//		throw new Exception("result error");
		//	}
		//}

		//[Benchmark]
		//public void Emit()
		//{
		//	// 100 * (5 + 5) * (6-2)
		//	DynamicMethod dm = new DynamicMethod(string.Empty, typeof(int), new Type[0]);
		//	ILGenerator il = dm.GetILGenerator();
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("100"));
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("5"));
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("5"));
		//	il.Emit(OpCodes.Add);
		//	il.Emit(OpCodes.Mul);
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("6"));
		//	il.Emit(OpCodes.Ldc_I4, -int.Parse("2"));
		//	il.Emit(OpCodes.Add);
		//	il.Emit(OpCodes.Mul);
		//	il.Emit(OpCodes.Ret);
		//	var f = (Func<int>)dm.CreateDelegate(typeof(Func<int>));
		//	var result = f();
		//	if (result != r)
		//	{
		//		throw new Exception("result error");
		//	}
		//}

		//public Func<AScript.ScriptContext, object> Compile()
		//{
		//	DynamicMethod dm = new DynamicMethod(string.Empty, typeof(object), new Type[0]);
		//	ILGenerator il = dm.GetILGenerator();
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("100"));
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("5"));
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("5"));
		//	il.Emit(OpCodes.Add);
		//	il.Emit(OpCodes.Mul);
		//	il.Emit(OpCodes.Ldc_I4, int.Parse("6"));
		//	il.Emit(OpCodes.Ldc_I4, -int.Parse("2"));
		//	il.Emit(OpCodes.Add);
		//	il.Emit(OpCodes.Mul);
		//	il.Emit(OpCodes.Ret);
		//	return (Func<AScript.ScriptContext, object>)dm.CreateDelegate(typeof(Func<AScript.ScriptContext, object>));
		//}

		// 不支持多语句
		//[Benchmark]
		//public void DynamicExpresso()
		//{
		//	var interpreter = new DynamicExpresso.Interpreter();
		//	var result = interpreter.Eval<int>(s);
		//	if (result != r)
		//	{
		//		throw new Exception("result error");
		//	}
		//}

	}
}
