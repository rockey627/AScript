using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AScript.TokenHandlers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AScript.Test.MSTests
{
	[TestClass]
	public class ScriptForTest
	{
		[TestMethod]
		public void Test17_CompileAll()
		{
			string s = @"
int n = 0;
var list = new List<int> { 10, 20, 30, 40, 50 };
for(var i = 0; i < list.Count; i++, n++)
{
	n+=list[i];
}
n";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(155, script.Eval(s));
		}

		[TestMethod]
		public void Test17()
		{
			string s = @"
int n = 0;
var list = new List<int> { 10, 20, 30, 40, 50 };
for(var i = 0; i < list.Count; i++, n++)
{
	n+=list[i];
}
n";

			int n = 0;
			var list = new List<int> { 10, 20, 30, 40, 50 };
			for (var i = 0; i < list.Count; i++, n++)
			{
				n += list[i];
			}

			var script = new Script();
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test16_CompileAll()
		{
			string s = @"
int n = 0;
var list = new List<int> { 10, 20, 30, 40, 50 };
for(var i = 0; i < list.Count; i++)
{
	n+=list[i];
}
n";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(150, script.Eval(s));
		}

		[TestMethod]
		public void Test16()
		{
			string s = @"
int n = 0;
var list = new List<int> { 10, 20, 30, 40, 50 };
for(var i = 0; i < list.Count; i++)
{
	n+=list[i];
}
n";
			var script = new Script();
			Assert.AreEqual(150, script.Eval(s));
		}

		[TestMethod]
		public void Test15_CompileAll()
		{
			string s = @"
int n = 0;
var arr = new int[] { 10, 20, 30, 40, 50 };
for(var i = 0; i < arr.Length; i++)
{
	n+=arr[i];
}
n";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(150, script.Eval(s));
		}

		[TestMethod]
		public void Test15()
		{
			string s = @"
int n = 0;
var arr = new int[] { 10, 20, 30, 40, 50 };
for(var i = 0; i < arr.Length; i++)
{
	n+=arr[i];
}
n";
			var script = new Script();
			Assert.AreEqual(150, script.Eval(s));
		}

		[TestMethod]
		public void Test14_readonly_CompileAll()
		{
			string s = @"
int n = 0;
for(readonly var i=1;i<=12;i++)
{
	n+=i;
}
n";
			int n = 0;
			for (var i = 1; i <= 12; i++)
			{
				n += i;
			}
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test14_readonly()
		{
			string s = @"
int n = 0;
for(readonly var i=1;i<=12;i++)
{
	n+=i;
}
n";
			int n = 0;
			for (var i = 1; i <= 12; i++)
			{
				n += i;
			}
			var script = new Script();
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test13_3()
		{
			string s = @"
int sum(int a) => a+1;
int n = 0;
for(var i=1;i<=12;i++)
{
	if (i % 2 == 0) n+=sum(i);
}
n";
			Func<int, int> sum = a => a + 1;
			int n = 0;
			for (var i = 1; i <= 12; i++)
			{
				if (i % 2 == 0) n += sum(i);
			}
			var script = new Script();
			script.Options.CompileMode = ECompileMode.Loop;
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test13_2()
		{
			string s = @"
int sum(int a) => a+1;
int n = 0;
for(var i=1;i<=12;i++)
{
	if (i % 2 == 0) n+=sum(i);
}
n";
			Func<int, int> sum = a => a + 1;
			int n = 0;
			for (var i = 1; i <= 12; i++)
			{
				if (i % 2 == 0) n += sum(i);
			}
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test13()
		{
			string s = @"
int sum(int a) => a+1;
int n = 0;
for(var i=1;i<=12;i++)
{
	if (i % 2 == 0) n+=sum(i);
}
n";
			Func<int, int> sum = a => a + 1;
			int n = 0;
			for (var i = 1; i <= 12; i++)
			{
				if (i % 2 == 0) n += sum(i);
			}
			var script = new Script();
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test12_2()
		{
			string s = @"
var list2 = new List<int>();
for(var i=1;i<=12;i++)
{
	if (i % 2 == 0) list2.Add(i);
}
list2";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			var list2 = script.Eval<List<int>>(s);
			Assert.AreEqual(6, list2.Count);
			Assert.AreEqual(2, list2[0]);
			Assert.AreEqual(4, list2[1]);
			Assert.AreEqual(6, list2[2]);
			Assert.AreEqual(8, list2[3]);
			Assert.AreEqual(10, list2[4]);
			Assert.AreEqual(12, list2[5]);
		}

		[TestMethod]
		public void Test12()
		{
			string s = @"
var list2 = new List<int>();
for(var i=1;i<=12;i++)
{
	if (i % 2 == 0) list2.Add(i);
}
list2";
			var script = new Script();
			var list2 = script.Eval<List<int>>(s);
			Assert.AreEqual(6, list2.Count);
			Assert.AreEqual(2, list2[0]);
			Assert.AreEqual(4, list2[1]);
			Assert.AreEqual(6, list2[2]);
			Assert.AreEqual(8, list2[3]);
			Assert.AreEqual(10, list2[4]);
			Assert.AreEqual(12, list2[5]);
		}

		[TestMethod]
		public void Test11_2()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 11) {return n+100;};
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.Loop;
			Assert.AreEqual(40, script.Eval(s));
			Assert.AreEqual(30, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test11()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 11) {return n+100;};
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(40, script.Eval(s));
			Assert.AreEqual(30, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test10_6()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 5) return n+100;
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.Loop;
			Assert.AreEqual(115, script.Eval(s));
			Assert.AreEqual(15, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test10_5()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 5) return n+100;
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(115, script.Eval(s));
			Assert.AreEqual(15, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test10_4()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 5) {return n+100;}
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(115, script.Eval(s));
			Assert.AreEqual(15, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test10_3()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	if (i == 5) {return n+100;};
	n+=3;
}
n+10
";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(115, script.Eval(s));
			Assert.AreEqual(15, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test10_2()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		if(a%2==0){n+=3;n+=2*5;continue}
		else if(a<4) {n+=2;break;}
		else return n+100;
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			bool isReturn = false;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					if (a % 2 == 0) { n += 3; n += 2 * 5; continue; }
					else if (a < 4) { n += 2; break; }
					else
					{
						n = n + 100;
						isReturn = true;
						break;
					}
					n++;
				}
				if (isReturn) break;
			}
			Console.WriteLine(n);

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test10_1()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		if(a%2==0){n+=3;n+=2*5;继续}
		else if(a<4) {n+=2;中断;}
		else return n+100;
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			bool isReturn = false;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					if (a % 2 == 0) { n += 3; n += 2 * 5; continue; }
					else if (a < 4) { n += 2; break; }
					else
					{
						n = n + 100;
						isReturn = true;
						break;
					}
					n++;
				}
				if (isReturn) break;
			}

			var script = new Script();
			script.Options.ThrowIfVariableNotExists = true;
			script.Context.AddTokenHandler("继续", ContinueTokenHandler.Instance);
			script.Context.AddTokenHandler("中断", BreakTokenHandler.Instance);
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test10()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		if(a%2==0){n+=3;n+=2*5;continue}
		else if(a<4) {n+=2;break;}
		else return n+100;
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			bool isReturn = false;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					if (a % 2 == 0) { n += 3; n += 2 * 5; continue; }
					else if (a < 4) { n += 2; break; }
					else
					{
						n = n + 100;
						isReturn = true;
						break;
					}
					n++;
				}
				if (isReturn) break;
			}

			var script = new Script();
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test09_2()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		if(a%2==0){n+=3;n+=2*5;continue}
		else if(a<4) {n+=2;break;}
		else{n-=5}
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					if (a % 2 == 0) { n += 3; n += 2 * 5; continue; }
					else if (a < 4) { n += 2; break; }
					else { n -= 5; }
					n++;
				}
			}

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test09()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		if(a%2==0){n+=3;n+=2*5;continue}
		else if(a<4) {n+=2;break;}
		else{n-=5}
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					if (a % 2 == 0) { n += 3; n += 2 * 5; continue; }
					else if (a < 4) { n += 2; break; }
					else { n -= 5; }
					n++;
				}
			}

			var script = new Script();
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test08_4()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++)
	foreach(var a in list) {
		n+=a+i;
		n++;
	};
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
				foreach (var a in list)
				{
					n += a + i;
					n++;
				}

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test08_3()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++)
	foreach(var a in list) {
		n+=a+i;
		n++;
	}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
				foreach (var a in list)
				{
					n += a + i;
					n++;
				}

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test08_2()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					n++;
				}
			}

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		[TestMethod]
		public void Test08()
		{
			string s = @"
int n = 0;
for(int i =0;i<10;i++){
	foreach(var a in list) {
		n+=a+i;
		n++;
	}
}
n
";
			var list = new List<int> { 1, 2, 3, 4, 5 };
			int n = 0;
			for (int i = 0; i < 10; i++)
			{
				foreach (var a in list)
				{
					n += a + i;
					n++;
				}
			}

			var script = new Script();
			script.Context.SetVar("list", list);
			Assert.AreEqual(n, script.Eval(s));
		}

		/*
.Loop  {
    .If ($n < 10) {
        .Block() {
            .Block() {
                .If (
                    $n % 2 == 0
                ) {
					$m += 1;
                    .Continue #Label1 { }
                } .Else {
                    .Default(System.Void)
                };
                $m += 3
            };
            .Label
            .LabelTarget #Label1:;
            $n++
        }
    } .Else {
        .Break #Label2 { }
    }
}
.LabelTarget #Label2:
		 * */
		[TestMethod]
		public void Test07_3()
		{
			string s = @"
int m=0;
int n = 0;
for(;n<10;n++) {
	if(n%2==0) {
		m+=1;
		continue;
	}
	m+=3;
}
m+=4;
m+15";

			int m = 0;
			int n = 0;
			for (; n < 10; n++)
			{
				if (n % 2 == 0)
				{
					m += 1;
					continue;
				}
				m += 3;
			}
			m += 4;
			int r = m + 15;

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(r, script.Eval(s));
			Assert.AreEqual(m, script.Context.EvalVar("m"));
			Assert.AreEqual(n, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test07_2()
		{
			string s = @"
int m=0;
int n = 0;
for(;n<10;n++) {
	m+=2;
	if(n%2==0) {
		m+=1;
		continue;
	}
	m+=3;
}
m+=4;
m+15";

			int m = 0;
			int n = 0;
			for (; n < 10; n++)
			{
				m += 2;
				if (n % 2 == 0)
				{
					m += 1;
					continue;
				}
				m += 3;
			}
			m += 4;
			int r = m + 15;

			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(r, script.Eval(s));
			Assert.AreEqual(m, script.Context.EvalVar("m"));
			Assert.AreEqual(n, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test07()
		{
			string s = @"
int m=0;
int n = 0;
for(;n<10;n++) {
	m+=2;
	if(n%2==0) {
		m+=1;
		continue;
	}
	m+=3;
}
m+=3;
m+15";

			int m = 0;
			int n = 0;
			for (; n < 10; n++)
			{
				m += 2;
				if (n % 2 == 0)
				{
					m += 1;
					continue;
				}
				m += 3;
			}
			m += 3;
			int r = m + 15;

			var script = new Script();
			Assert.AreEqual(r, script.Eval(s));
			Assert.AreEqual(m, script.Context.EvalVar("m"));
			Assert.AreEqual(n, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test06_2()
		{
			string s = "int m=0;int n=5;for(;n<10;) {m+=2;n++}m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test06()
		{
			string s = "int m=0;int n=5;for(;n<10;) {m+=2;n++}m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test05_2()
		{
			string s = "int m=0;int n=5;for(;n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test05()
		{
			string s = "int m=0;int n=5;for(;n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test04_2()
		{
			string s = "int m=0;int n=5;for(;n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test04()
		{
			string s = "int m=0;int n=5;for(;n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(28, script.Eval(s));
			Assert.AreEqual(13, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test03_2()
		{
			string s = "int m=0;for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test03()
		{
			string s = "int m=0;for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test02_2()
		{
			string s = "int m=0;int n=5;for(n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test02()
		{
			string s = "int m=0;int n=5;for(n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01_6()
		{
			string s = "for(n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("m", 0);
			script.Context.SetVar("n", 0);
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(10, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01_5()
		{
			string s = "for(int n=a; n<max;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("m", 0);
			script.Context.SetVar("a", 0);
			script.Context.SetVar("max", 10);
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01_4()
		{
			string s = "for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			script.Context.SetVar("m", 0);
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01_3()
		{
			string s = "for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Context.SetVar("m", 0);
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01_2()
		{
			string s = "int m=0;for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}

		[TestMethod]
		public void Test01()
		{
			string s = "int m=0;for(int n=0; n<10;n++) m+=2;m+=3;m+15";
			var script = new Script();
			Assert.AreEqual(38, script.Eval(s));
			Assert.AreEqual(23, script.Context.EvalVar("m"));
			Assert.AreEqual(null, script.Context.EvalVar("n"));
		}
	}
}
