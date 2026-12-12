using AScript.Generation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public void Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		protected int add(int x, int y)
		{
			return x + y;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			generator.Options.MethodReturnType = typeof(int);
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		public int Eval()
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

	}
}
