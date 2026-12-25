using AScript.Generation;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;

namespace AScript.Test.MSTests.Generation
{
	[TestClass]
	public sealed class CommonTest
	{
		[TestMethod]
		public void Test01_int()
		{
			string source = @"
int a = 10;
int b = 20;
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test02_void()
		{
			string source = @"
int a = 10;
int b = 20;
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual void Eval()
		{
			int a = 10;
			int b = 20;
			a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test03_func()
		{
			string source = @"
int add(int x, int y) => x + y;
int a = 10;
int b = 20;
add(a,b);
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		protected int add(int x, int y)
		{
			return x + y;
		}

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			return add(a, b);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test04_block()
		{
			string source = @"
int a = 10;
int b = 20;
{
	int c=30;
	a+=c;
}
a + b;
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			{
				int c = 30;
				a += c;
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test04_block2()
		{
			string source = @"
int a = 10;
int b = 20;
{
	int c=30;
	a+=c;
a + b;
}
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			{
				int c = 30;
				a += c;
				return a + b;
			}
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test05_block2()
		{
			string source = @"
int a = 10;
int b = 20;
{
	int c=30;
	{
		int d=50;
		b+= d;
	}
	a+=c;
}
a + b;
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			{
				int c = 30;
				{
					int d = 50;
					b += d;
				}
				a += c;
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test06_if()
		{
			string source = @"
int a = 10;
int b = 20;
if (a>20){
	a+=6;
	b+=6;
} else if (a >10) a+=10;
else{
b+=20;
}
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			if (a > 20)
			{
				a += 6;
				b += 6;
			}
			else if (a > 10) a += 10;
			else
			{
				b += 20;
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test07_for()
		{
			string source = @"
int a = 10;
int b = 20;
for(var i=0;i<5;i++){
a=b+2;
if (a>20){
	a+=6;
	b+=6;
} else if (a >10) a+=10;
else{
b+=20;
}
}
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			for (var i = 0; i < 5; i++)
			{
				a = b + 2;
				if (a > 20)
				{
					a += 6;
					b += 6;
				}
				else if (a > 10) a += 10;
				else
				{
					b += 20;
				}
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test07_for2()
		{
			string source = @"
int a = 10;
int b = 20;
for(var i=0;i<5;i++,a++){
a=b+2;
if (a>20){
	a+=6;
	b+=6;
} else if (a >10) a+=10;
else{
b+=20;
}
}
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			for (var i = 0; i < 5; i++, a++)
			{
				a = b + 2;
				if (a > 20)
				{
					a += 6;
					b += 6;
				}
				else if (a > 10) a += 10;
				else
				{
					b += 20;
				}
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test08_while()
		{
			string source = @"
int a = 10;
int b = 20;
var i=0;
while(i<10){
	a=b+2;
	i++;
	if (a>20){
		a+=6;
		b+=6;
	} else if (a >10) a+=10;
	else{
	   b+=20;
	}
}
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var i = 0;
			while (i < 10)
			{
				a = b + 2;
				i++;
				if (a > 20)
				{
					a += 6;
					b += 6;
				}
				else if (a > 10) a += 10;
				else
				{
					b += 20;
				}
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test09_do_while()
		{
			string source = @"
int a = 10;
int b = 20;
var i=0;
do{
	a=b+2;
	i++;
	if (a>20){
		a+=6;
		b+=6;
	} else if (a >10) a+=10;
	else{
	   b+=20;
	}
}while(i<10);
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var i = 0;
			do
			{
				a = b + 2;
				i++;
				if (a > 20)
				{
					a += 6;
					b += 6;
				}
				else if (a > 10) a += 10;
				else
				{
					b += 20;
				}
			} while (i < 10);
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test09_do_while2()
		{
			string source = @"
int a = 10;
int b = 20;
var i=0;
do i++ while(i<10);
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var i = 0;
			do i++; while (i < 10);
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_01_Array()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new int[]{1,2,3,4};
a + b + list[2]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new int[] { 1, 2, 3, 4 };
			return a + b + list[2];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_01_Array2()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new int[4]{1,2,3,4};
a + b + list[2]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new int[4] { 1, 2, 3, 4 };
			return a + b + list[2];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_01_Array3()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new int[4];
a + b + list[2]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new int[4];
			return a + b + list[2];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_02_List()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new List<int>{1,2,3,4};
a + b + list[2]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new List<int>() { 1, 2, 3, 4 };
			return a + b + list[2];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_02_List2()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new List<int>(10){1,2,3,4};
a + b + list[2]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new List<int>(10) { 1, 2, 3, 4 };
			return a + b + list[2];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_02_List3()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new List<int>();
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new List<int>();
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_new_03_object()
		{
			string source = @"
int a = 10;
int b = 20;
var person = new Person(){Name='hello',Age=18};
a + b + person.Age + person.GetAge()
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var person = new Person()
			{
				Name = ""hello"",
				Age = 18
			};
			return a + b + person.Age + person.GetAge();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test11_foreach()
		{
			string source = @"
int a = 10;
int b = 20;
var i=0;
var list = new int[]{1,2,3,4};
foreach(var item in list){
	a=b+2;
	i++;
	if (a>20){
		a+=6;
		b+=6;
		continue;
	} else if (a >10) a+=10;
	else{
	   b+=20;
		break;
	}
}
a + b
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var i = 0;
			var list = new int[] { 1, 2, 3, 4 };
			foreach (var item in list)
			{
				a = b + 2;
				i++;
				if (a > 20)
				{
					a += 6;
					b += 6;
					continue;
				}
				else if (a > 10) a += 10;
				else
				{
					b += 20;
					break;
				}
			}
			return a + b;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test12_using()
		{
			string source = @"
using Consoles1.Test;
context age int;
parameter name string;

int a = 10;
int b = 20;
a + b+age
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;
using Consoles1.Test;

namespace Test
{
	public partial class MyClass
	{
		public string name { get; private set; }

		public int age { get; set; }

		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval(string name)
		{
			this.name = name;
			if (this.Context != null)
			{
				if (this.Context.TryGetValue(""age"", out var __age__))
				{
					this.age = (int)__age__;
				}
			}

			int a = 10;
			int b = 20;
			return a + b + age;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test13_funcs()
		{
			// 前面的函数定义输出为成员方法，后面的语句写入入口方法
			string source = @"
int add(int x, int y) => x + y;
int mul(int x, int y) => x * y;
int a = 10;
int b = 20;
add(a, b);
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		protected int add(int x, int y)
		{
			return x + y;
		}

		protected int mul(int x, int y)
		{
			return x * y;
		}

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			return add(a, b);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test14_context_node_value()
		{
			// 上下文变量的初始化值为节点时，由生成器输出节点内容
			var generator = new Generator("int a = 10;", false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var node = Script.BuildNode(null, generator.Context, null, "new List<int>() { 1, 2 }");
			generator.ContextVariables["list"] = new GenerateVariable("System.Collections.Generic.List<int>", node);
			var code = generator.Generate();
			StringAssert.Contains(code, "public System.Collections.Generic.List<int> list { get; set; } = new List<int>() { 1, 2 };");
		}

		[TestMethod]
		public void Test15()
		{
			string source = @"
int a = 10;
int b = 20;
a == b?1:2;
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			return a == b ? 1 : 2;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test16_try_catch_1()
		{
			string source = @"
int a = 10;
int b = 20;
try{
return a == b?1:2;
}catch{
return 0;
}
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			try
			{
				return a == b ? 1 : 2;
			}
			catch
			{
				return 0;
			}
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test16_try_catch_2()
		{
			string source = @"
int a = 10;
int b = 20;
try{
return a == b?1:2;
}catch(Exception ex1){
return 0;
}
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			try
			{
				return a == b ? 1 : 2;
			}
			catch (System.Exception ex1)
			{
				return 0;
			}
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test16_try_catch_3()
		{
			string source = @"
int a = 10;
int b = 20;
try{
return a == b?1:2;
}catch(Exception ex1){
return 0;
}finally{
a = 50;
}
b = 100;
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			try
			{
				return a == b ? 1 : 2;
			}
			catch (System.Exception ex1)
			{
				return 0;
			}
			finally
			{
				a = 50;
			}
			return b = 100;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test17_throw()
		{
			string source = @"
int a = 10;
int b = 20;
try{
return a == b?1:2;
}catch(Exception ex1){
throw new Exception('error:'+ex1.Message);
}finally{
a = 50;
}
b = 100;
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			try
			{
				return a == b ? 1 : 2;
			}
			catch (System.Exception ex1)
			{
				throw new System.Exception(""error:"" + ex1.Message);
			}
			finally
			{
				a = 50;
			}
			return b = 100;
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test18_array()
		{
			string source = @"
int a = 10;
int b = 20;
var list = new int[]{1,2,3,4};
var aa = list[1:2]
b + aa[1]
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			int a = 10;
			int b = 20;
			var list = new int[] { 1, 2, 3, 4 };
			var aa = list[1..2];
			return b + aa[1];
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test19_linq_where()
		{
			string source = @"
var list = new List<int>();
var q = from a in list
	where a > 20
	select a;
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list = new List<int>();
			var q = from a in list
				where a > 20
				select a;
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test20_linq_multi_from()
		{
			string source = @"
var list1 = new List<int>();
var list2 = new List<int>();
var q = from a in list1
	from b in list2
	where a == b
	orderby a descending
	select new { a, b };
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list1 = new List<int>();
			var list2 = new List<int>();
			var q = from a in list1
				from b in list2
				where a == b
				orderby a descending
				select new { a, b };
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test21_linq_group_by()
		{
			string source = @"
var list = new List<int>();
var q = from a in list
	group a by a into g
	select new { g.Key, Count = g.Count() };
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list = new List<int>();
			var q = from a in list
				group a by a into g
				select new { g.Key, Count = g.Count() };
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test22_linq_join()
		{
			string source = @"
var list1 = new List<int>();
var list2 = new List<int>();
var q = from a in list1
	join b in list2 on a equals b
	where b > 10
	select a;
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list1 = new List<int>();
			var list2 = new List<int>();
			var q = from a in list1
				join b in list2 on a equals b
				where b > 10
				select a;
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test23_linq_leftjoin()
		{
			string source = @"
var list1 = new List<int>();
var list2 = new List<int>();
var q = from a in list1
	join b in list2 on a equals b into bb
	from c in bb.DefaultIfEmpty()
	where c > 10
	select a;
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list1 = new List<int>();
			var list2 = new List<int>();
			var q = from a in list1
				join b in list2 on a equals b into bb
				from c in bb.DefaultIfEmpty()
				where c > 10
				select a;
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test24_linq_leftjoin_syntax()
		{
			// left join 在语法树中为分组连接（GroupJoin）+ DefaultIfEmpty，输出为分组连接的写法
			string source = @"
var list1 = new List<int>();
var list2 = new List<int>();
var q = from a in list1
	left join b in list2 on a equals b
	where b > 10
	select new { a, b };
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list1 = new List<int>();
			var list2 = new List<int>();
			var q = from a in list1
				join b in list2 on a equals b into ___b
				from b in ___b.DefaultIfEmpty()
				where b > 10
				select new { a, b };
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test24_linq_rightjoin_syntax()
		{
			// left join 在语法树中为分组连接（GroupJoin）+ DefaultIfEmpty，输出为分组连接的写法
			string source = @"
var list1 = new List<int>();
var list2 = new List<int>();
var q = from a in list1
	right join b in list2 on a equals b
	where b > 10
	select new { a, b };
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list1 = new List<int>();
			var list2 = new List<int>();
			var q = from b in list2
				join a in list1 on b equals a into ___a
				from a in ___a.DefaultIfEmpty()
				where b > 10
				select new { a, b };
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test25()
		{
			string source = @"
var list = new List<int>();
var q = list.GroupBy(a=>a).Select(g=>new {g.Key,Count = g.Count()});
return q.Count();
";
			var generator = new Generator(source, false);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			generator.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public IDictionary<string, object> Context { get; set; }

		public virtual int Eval()
		{
			var list = new List<int>();
			var q = list.GroupBy(a => a).Select(g => new 
			{
				Key = g.Key,
				Count = g.Count()
			});
			return q.Count();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

	}
}
