# AScript

## 相关文章

* [AScript轻量级动态脚本引擎](https://www.cnblogs.com/rockey627/p/19843135)
* [AScript如何实现中文脚本引擎](https://www.cnblogs.com/rockey627/p/19849198)
* [AScript扩展多种脚本语言](https://www.cnblogs.com/rockey627/p/19854860)
* [AScript函数体系详解](https://www.cnblogs.com/rockey627/p/19897604)
* [AScript之eval函数详解](https://www.cnblogs.com/rockey627/p/19967057)
* [基于AScript的python3脚本语言发布啦](https://www.cnblogs.com/rockey627/p/19971851)
* [AScript中一个很有意思的语法](https://www.cnblogs.com/rockey627/p/19998021)
* [AScript之匿名类型与动态类型](https://www.cnblogs.com/rockey627/p/20058232)
* [AScript如何实现LINQ语法](https://www.cnblogs.com/rockey627/p/20065217)
* [AScript异步执行与await关键字](https://www.cnblogs.com/rockey627/p/20111832)
* [AScript定制left/right join查询语法](https://www.cnblogs.com/rockey627/p/20176770)
* [AScript之事件处理脚本](https://www.cnblogs.com/rockey627/p/20315661)
* [基于AScript的SQL脚本语言发布啦](https://www.cnblogs.com/rockey627/p/20385305)
* [基于AScript的JavaScript脚本语言发布啦](https://www.cnblogs.com/rockey627/p/21601395)
* [基于AScript的Lua脚本语言发布啦](https://www.cnblogs.com/rockey627/p/22454219)
* [AScript之编译递归函数](https://www.cnblogs.com/rockey627/p/22831561)
* [AScript之字符串模板](https://www.cnblogs.com/rockey627/p/23539216)
* [基于AScript的Go脚本语言发布啦](https://www.cnblogs.com/rockey627/p/23772104)
* [AScript正式推出Template模板引擎](https://www.cnblogs.com/rockey627/p/23794430)
* [ATemplate一个堪比Razor的模板引擎](https://www.cnblogs.com/rockey627/p/23882740)

QQ交流群：1124393316

## 介绍

三大功能：
1. AScript脚本引擎
2. ATemplate模板引擎
3. A3模板

安装：`install-package AScript`

## AScript脚本引擎

* 支持注入变量
* 支持定义变量
* 支持注入函数
* 支持定义函数
* 支持注入类型
* 支持异步
* 支持16进制整数表示：0x0A
* 支持多语句：用分号分隔多条语句
* 支持行注释：// 行注释
* 支持块注释：/* 块注释 */
* 支持if/else语句
* 支持for/while/do while/foreach语句
* 支持continue/break/return
* 支持throw语句
* 支持try-catch-finally语句
* 支持自定义语法解析（自定义关键字）
* 支持流式读取表达式
* 支持自定义脚本语言，已实现CSharp/Python3/SQL/JavaScript/Lua/Go六种语言
* 支持2种执行模式：
1. 解析执行：解析过程中计算结果，对于非循环语句有较高的性能及低内存，有循环语句则建议使用第2种编译执行方式
```C#
var script = new Script();
var result = script.Eval("5+8*6");
Assert.AreEqual(53, result);
```
2. 编译执行：解析过程中构建Expression表达式树，编译结果可缓存，对于执行频率高的表达式建议使用编译缓存方式执行，提高性能
```C#
// 方式1
var script = new Script();
var result = script.Eval("5+8*6", ECompileMode.All);
// 方式2
var script = new Script();
script.Options.CompileMode = ECompileMode.All;
var result = script.Eval("5+8*6");
// 方式3（缓存）
var script = new Script();
// -1表示缓存时间为永久缓存
var result = script.Eval("5+8*6", -1);
```
* 上下文环境会缓存临时变量及函数，编译执行模式可关闭该缓存（获得更高的性能）
```C#
var script = new Script();
script.Options.CompileMode = ECompileMode.All;
//script.Options.RewriteVariables = false;
//script.Options.RewriteFunctions = false;
script.Eval("int sum(int a, int b)=>a+b;int n=10;sum(n,5)");
script.Eval("n+6"); // 如果RewriteVariables为false，则抛异常变量n不存在
script.Eval("sum(10,20)"); // 如果RewriteFunctions为false，则抛异常函数sum不存在
var sum = script.Context.GetFunc<int, int, int>("sum");
int result = sum(10, 20);
```

#### 注入类型及类型中的方法
```C#
var script = new Script();
script.Context.AddType<Person>();
script.Eval("var p1 = new Person('tom', 20); p1.SayHello()"); // Hello, my name is tom, I'm 20 years old
script.Eval("var p2 = Person.Create('john', 35); p2.SayHello()"); // Hello, my name is john, I'm 35 years old

// 添加类中的所有公开静态方法
script.Context.AddFunc<Person>();
script.Eval("var p3 = Create('jim', 15); p3.SayHello()"); // Hello, my name is jim, I'm 15 years old
// 添加类中的所有公开实例方法
var p = new Person("san", 27);
script.Context.AddFunc(p);
script.Eval("SayHello()"); // Hello, my name is san, I'm 27 years old

public class Person
{
	public string Name { get; set; }
	public int Age { get; set; }

	public event EventHandler<EventArgs> Saying;

	public Person() { }
	public Person(string name, int age)
	{
		this.Name = name;
		this.Age = age;
	}
	
	protected virtual void OnSaying(EventArgs e)
	{
		this.Saying?.Invoke(this, e);
	}

	public string SayHello()
	{
		OnSaying(EventArgs.Empty);
		return $"Hello, my name is {this.Name}, I'm {this.Age} years old";
	}

	public static Person Create(string name, int age)
	{
		return new Person(name, age);
	}
}
```

#### 变量

```C#
var script = new Script();
script.Context.SetVar("m", 6);
var result = script.Eval("int n=8;n+m+10*(3+0x0A)");
Assert.AreEqual(8 + 6 + 10 * (3 + 0x0A), result);
```

#### 匿名类型
```C#
string s = @"
var a = new { Name='tony', Age=20 }
a.Name + ':' + a.Age
";
var script = new Script();
Assert.AreEqual("tony:20", script.Eval(s));
var a = script.Eval("a");
// 获取脚本中定义的匿名类型
var type = Script.AnonymousTypes.CreateType(new[] { "Name", "Age" }, new[] { typeof(string), typeof(int) });
Assert.IsInstanceOfType(a, type);
dynamic d = a;
Assert.AreEqual("tony", d.Name);
Assert.AreEqual(20, d.Age);
Assert.AreEqual("{ Name = tony, Age = 20 }", a.ToString());
```

#### 动态类型
```C#
string s = @"
var a = new ExpandoObject();
a.Name = 'jim';
a.Age = 23;
a
";
var script = new Script();
dynamic a = script.Eval(s);
Assert.IsInstanceOfType(a, typeof(ExpandoObject));
Assert.AreEqual("jim", a.Name);
Assert.AreEqual(23, a.Age);
```

#### 类型转换
```C#
string s = "int n = 10; n+(long)n";
var script = new Script();
var r = script.Eval(s, out var type);
Assert.AreEqual(20L, r);
Assert.AreEqual(typeof(long), type);
```

#### 注入函数
```C#
var script = new Script();
script.Context.AddFunc<int, int, int>("sum", (a, b) => a + b);
script.Context.AddFunc<int, int, int, int>("sum", (a, b, c) => a + b + c);
script.Context.AddFunc<int, int, int>("mult", (a, b) => a * b);
Assert.AreEqual(1+2+8+1+2+3+5*6, script.Eval("sum(1,2)+8+sum(1,2,3)+mult(5,6)"));
```

#### 自定义函数
```C#
string s = @"
int exec(int a, int b) {
	var n=mult(a,10);
	n+b;
}
// 2个数相加
int sum(int a, int b)=>a+b;
// 3个数相加
int sum(int a, int b, int c)=>a+b+c;
// 乘法
int mult(int a, int b)=>a*b;
/* 
调用函数计算结果：
1 + 2 + 8 + 1 + 2 + 3 + 5 * 6
*/
sum(1,2)+8+sum(1,2,3)+mult(5,6)
";
var script = new Script();
var result = script.Eval(s);
Assert.AreEqual(1 + 2 + 8 + 1 + 2 + 3 + 5 * 6, result);
Assert.AreEqual(1 + 2 + 8, script.Eval("sum(1,2)+8"));
Assert.AreEqual(5 * 10 + 2 + 8, script.Eval("exec(5,2)+8"));
```

#### 递归
```C#
string s = @"
int exec(int a) {
	if (a < 1) return 0;
	a + exec(a-1);
}
exec(5)
";
var script = new Script();
Assert.AreEqual(15, script.Eval(s));
Assert.AreEqual(55, script.Eval("exec(10)"));
```

#### 事件
示例1：
```C#
var s = @"
var p = new Person('tom', 20);
p.Saying += (ss,ee)=>{
	(ss as Person).Age+=1;
}
p.SayHello();
p.SayHello();
";
var script = new Script();
script.Context.AddType<Person>();
Assert.AreEqual("Hello, my name is tom, I'm 22 years old", script.Eval(s));
```
示例2：
```C#
var s = @"
void saying(object sender, EventArgs e) {
	(sender as Person).Age+=1;
}
var p = new Person('tom', 20);
p.Saying += saying;
p.SayHello();
p.Saying -= saying;
p.SayHello();
";
var script = new Script();
script.Context.AddType<Person>();
Assert.AreEqual("Hello, my name is tom, I'm 21 years old", script.Eval(s));
```
示例3：
```C#
var s = @"
void saying(object sender, EventArgs e) {
	(sender as Person).Age+=1;
}
var p = new Person('tom', 20);
p.Saying += saying;
p.SayHello();
p.SayHello();
";
var script = new Script();
script.Context.AddType<Person>();
Assert.AreEqual("Hello, my name is tom, I'm 22 years old", script.Eval(s));
var p = script.Eval<Person>("p");
Assert.AreEqual("Hello, my name is tom, I'm 23 years old", p.SayHello());
var handle = script.Context.GetEvent<EventHandler<EventArgs>>("saying");
p.Saying -= handle;
Assert.AreEqual("Hello, my name is tom, I'm 23 years old", p.SayHello());
```

#### 字符串插值
```C#
string s = "var name='tom'; $'hello {name}, 5+8={5+8}'";
var script = new Script();
Assert.AreEqual("hello tom, 5+8=13", script.Eval(s));
```

#### 字符串索引和截取
```C#
var script = new Script();
Assert.AreEqual('e', script.Eval("'hello'[1]"));
Assert.AreEqual('e', script.Eval("'hello'[-4]"));
Assert.AreEqual("ell", script.Eval("'hello'[1:4]"));
Assert.AreEqual("ell", script.Eval("'hello'[-4:-1]"));
```

#### 数组
```C#
var arr = new [] { 1, 2, 3};
var arr = new int[] { 1, 2, 3 };
arr.Length;
arr[0];
```

#### 列表
```C#
var script = new Script();
var result1 = (List<int>)script.Eval("var list1 = [0,1,2,3,4]; list1[1:4]");
var result2 = (List<int>)script.Eval("var list2 = new List<int> { 0,1,2,3,4 }; list2[-4:-1]");
CollectionAssert.AreEqual(new List<int> { 1, 2, 3 }, result1);
CollectionAssert.AreEqual(new List<int> { 1, 2, 3 }, result2);
Assert.AreEqual(1, script.Eval("list1[1]"));
Assert.AreEqual(1, script.Eval("list1[-4]"));
```

#### 点操作符
```C#
var script = new Script();
Assert.AreEqual(DateTime.Now.Year, script.Eval("DateTime.Now.Year"));
Assert.AreEqual(int.MaxValue, script.Eval("int.MaxValue"));
Assert.AreEqual("hello".Length, script.Eval("'hello'.Length"));
Assert.AreEqual("hello".Substring(1, 2), script.Eval("'hello'.Substring(1, 2)"));
```

#### for循环
```C#
string s = @"
int total=0;
for(var i=1; i<=10; i++) {
	total += i;
}
total";
var script = new Script();
Assert.AreEqual(55, script.Eval(s));
```

#### foreach循环
```C#
string s = @"
int n=0;
var list = new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
foreach(var item in list)
{
	if (item % 2 == 0) continue;
	if (item >10) break;
	n+=item;
}
n";

var script = new Script();
Assert.AreEqual(25, script.Eval(s));
// 编译缓存方式执行
Assert.AreEqual(25, script.Eval(s, -1));
```

#### while循环
```C#
string s = @"
int total=0;
int n = 1;
while(n <= 10) {
	total += n;
	n++;
}
total";
var script = new Script();
Assert.AreEqual(55, script.Eval(s));
```

#### case when（AScript定制语法）
与C#中的switch语法不同，语句块中不需要break，并且整体语句返回对应when或default语句的值。
```C#
var s = @"
var n=1;
case(n) {
when 0:
when 1:
	int m=6;
	m+4;
when 2: 20;
default:
	int m=9
	m+21;
}
";
var script = new Script();
Assert.AreEqual(10, script.Eval(s));
```

#### 异常处理
```C#
string s = @"
int n=0;
try {
	throw new FormatException('error');
} catch(ArgumentException) {
	n=1;
} catch(FormatException) {
	n=2;
} catch(Exception) {
	n=10;
} finally {
	n+=100
}
n;
";
var script = new Script();
Assert.AreEqual(102, script.Eval(s));
```

#### LINQ
* group
```C#
string s = @"
var persons = new[] { new Person(""tom"", 20), new Person(""jim"", 25), new Person(""san"", 18), new Person(""kit"", 25) }.AsQueryable();
var q = from a in persons
		group a by a.Age into g
		select new { g.Key, Count = g.Count() };
q.ToList()
";
var script = new Script();
script.Context.AddType<Person>();
var list = script.Eval<IList>(s);
Assert.AreEqual(3, list.Count);
dynamic d0 = list[0];
Assert.AreEqual(20, d0.Key);
Assert.AreEqual(1, d0.Count);
dynamic d1 = list[1];
Assert.AreEqual(25, d1.Key);
Assert.AreEqual(2, d1.Count);
dynamic d2 = list[2];
Assert.AreEqual(18, d2.Key);
Assert.AreEqual(1, d2.Count);
```
* join
```C#
from p in persons
join a in addresses on p.Id equals a.UserId
where p.Age > 20
```
* left join（AScript定制语法）
```C#
// 写法1
from p in persons
join a in addresses on p.Id equals a.UserId into aa
from a in aa.DefaultIfEmpty()
// 写法2
from p in persons
left join a in addresses on p.Id equals a.UserId
```
* right join（AScript定制语法）
```C#
from p in persons
right join a in addresses on p.Id equals a.UserId
```
实际会转换为left join：
```C#
from a in addresses
left join p in persons on a.UserId equals p.Id
```
* orderby
asc/desc为AScript定制语法，也支持C#标准语法ascending/descending
```C#
from p in persons
orderby p.Age desc
```

#### Queryable扩展方法
Queryable中的扩展方法，包含Where/Select/OrderBy/Skip/Take/FirstOrDefault/SelectMany/Join等等。
注：.NET10新增了LeftJoin/RightJoin扩展方法
```C#
string s = @"
var q = [1,2,3,4,5].AsQueryable();
var r = q.Where(a=>a%2==0).ToList();
";
var script = new Script();
var r = script.Eval(s);
Assert.IsInstanceOfType(r, typeof(List<int>));
Assert.AreEqual("2,4", string.Join(',', (List<int>)r));
```

#### Enumerable扩展方法
Enumerable中的扩展方法，包含Where/Select/OrderBy/Skip/Take/FirstOrDefault/SelectMany/Join等等。
```C#
string s = @"
var r = [1,2,3,4,5].Where(a=>a%2==0).ToList();
";
var script = new Script();
var r = script.Eval(s);
Assert.IsInstanceOfType(r, typeof(List<int>));
Assert.AreEqual("2,4", string.Join(',', (List<int>)r));
```

#### LINQ动态扩展
* 示例1
```C#
List<int> list = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
var result = list.WhereScript(x => "x % 2 == 0").ToList();
```
* 示例2
动态脚本中注入变量和函数
```C#
var context = new ScriptContext();
context.SetVar("n", 3);
context.AddFunc<int, bool>("isOdd", a => a % 2 == 1);
var list = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
var result = list.WhereScript(x => "x % n == 0 && isOdd(x)", context).ToList();
CollectionAssert.AreEqual(new List<int> { 3, 9 }, result);
```
* 示例3
动态脚本使用Sql语言
```C#
var context = new ScriptContext();
context.Lang = SqlLang.Instance;
context.SetVar("n", 3);
context.AddFunc<int, bool>("isOdd", a => a % 2 == 1);
var list = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
var result = list.WhereScript(x => "x % n = 0 and isOdd(x)", context).ToList();
CollectionAssert.AreEqual(new List<int> { 3, 9 }, result);
```

#### static语句
static语句是在编译期间进行解析执行，即static语句不参与编译，而是直接执行结果。
注意：static语句中使用的变量也必须在static语句中定义的，否则报错变量不存在。
```C#
var s = @"
static int n = 10; // 直接执行，不参与编译
static x = n * 2; // 直接执行，不参与编译
int y = static n * 2; // 编译结果：y = 20
/*
int m=20;
int a = static m * 2; // 报错：variable m is not exists
*/
int z = n * 2; // 编译结果：z = n * 2
x+y+z;
";
var script = new Script();
// 编译
var func = script.Compile<int>(s);
Assert.AreEqual(10, script.Context.EvalVar("n"));
Assert.AreEqual(20, script.Context.EvalVar("x"));
Assert.IsNull(script.Context.EvalVar("y"));
Assert.IsNull(script.Context.EvalVar("z"));
// 执行
Assert.AreEqual(60, func());
```

#### 自定义语法解析

* 注：自定义语法解析需要谨慎处理，否则会破坏后续语法解析，导致脚本执行异常或者执行结果不符合预期。

```C#
string s = @"
int n=0;
var list = new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
foreach(var item in list)
{
	if (item % 2 == 0) 继续;
	if (item >10) 中断;
	n+=item;
}
n";

var script = new Script();
script.Context.AddTokenHandler("继续", ContinueTokenHandler.Instance);
script.Context.AddTokenHandler("中断", BreakTokenHandler.Instance);
Assert.AreEqual(25, script.Eval(s));
```

#### 多脚本语言
脚本中使用`@lang/@end`语法嵌入其他语言，如果没有`@end`，则表示后面的脚本都指定该语言执行。
```C#
string s = @"
int n=10;
@lang python3
def sum(a,b):
	return a+b
@end
@lang sql
declare m int;
set m=20;
@end
sum(m, n)";
var script = new Script();
Assert.AreEqual(30, script.Eval(s));
```

#### 编译
```C#
var script = new Script();
//var func = script.Compile<int, int, int>("a+b*2", "a", "b");
var func = script.Compile<Func<int, int, int>>("a+b*2", new[] { "a", "b" });
Assert.IsNotNull(func);
Assert.AreEqual(11, func(3, 4));
```

#### Lambda
脚本生成Lambda表达式，应用场景：脚本->LINQ
```C#
var script = new Script();
var whereCondition = script.Lambda<Person, bool>("p.Name=='tom' || p.Name=='jim'", "p");
IQueryable<Person> query = ...;
var list = query.Where(whereCondition).ToList();
```

#### 异步和await
```C#
Func<int, int, Task<int>> sum = async (a, b) =>
{
	await Task.Delay(1000);
	return a + b;
};
var script = new Script();
script.Context.AddFunc("sum", sum);
// 方式一：EvalAsync异步执行await脚本，传递async/await到脚本
var result = await script.EvalAsync("await sum(5, 10)");
Assert.AreEqual(15, result.Value);
Assert.AreEqual(typeof(int), result.Type);
// 方式二：Eval同步执行await脚本，脚本实际调用Task.Wait() + Task<T>.Result
var result = script.Eval("await sum(5, 10)", out var type);
Assert.AreEqual(15, result);
Assert.AreEqual(typeof(int), type);
// 超时取消
var cts = new CancellationTokenSource(100);
await Assert.ThrowsExceptionAsync<OperationCanceledException>(async () =>
{
	await script.EvalAsync("(await sum(5, 10)) + 5", cancellationToken: cts.Token);
});
// @@CancellationToken关键字：异步执行值为参数中的cts.Token，同步执行值为CancellationToken.None
await Assert.ThrowsExceptionAsync<TaskCanceledException>(async () =>
{
	await script.EvalAsync("await Task.Delay(1000, @@CancellationToken)", cancellationToken: cts.Token);
});
```

#### 扩展构造函数
方法名格式：new_{类型名称}
```C#
string s = @"
// 脚本中扩展构造函数
Person new_Person(string firstName, string lastName) {
	var name = firstName + lastName;
	return new Person { Name = name };
}
// 调用脚本中扩展的构造函数
var p1 = new Person('张', '三');
// 调用外部扩展的构造函数
var p2 = new Person('李四');
";
var script = new Script();
script.Context.AddType<Person>();
script.Context.AddFunc<string, Person>("new_Person", name => new Person { Name = name });
script.Eval(s);
var p1 = script.Eval<Person>("p1");
var p2 = script.Eval<Person>("p2");
Assert.AreEqual("张三", p1.Name);
Assert.AreEqual("李四", p2.Name);
```

#### 扩展静态方法
方法名格式：{类型名称}_{方法名}
```C#
string s = @"
// 脚本中扩展静态方法
Person Person_Create(string firstName, string lastName) {
	var name = firstName + lastName;
	return new Person { Name = name };
}
// 调用脚本中扩展的静态方法
var p1 = Person.Create('张', '三');
// 调用外部扩展的静态方法
var p2 = Person.Create('李四');
";
var script = new Script();
script.Context.AddType<Person>();
script.Context.AddFunc<string, Person>("Person_Create", name => new Person { Name = name });
script.Eval(s);
var p1 = script.Eval<Person>("p1");
var p2 = script.Eval<Person>("p2");
Assert.AreEqual("张三", p1.Name);
Assert.AreEqual("李四", p2.Name);
```

#### 扩展实例方法
方法第1个参数为要扩展的实例类型参数
```C#
string s = @"
// 脚本中扩展实例方法
string SayHi(Person p, string yourName) {
	var hi = $'hi {yourName}, my name is {p.Name}';
	return hi;
}
var p = new Person('tom', 20);
// 调用脚本中扩展的实例方法
var hi = p.SayHi('john');
// 调用外部扩展的实例方法
var night = p.SayGoodNight('john');
";
var script = new Script();
script.Context.AddType<Person>();
script.Context.AddFunc<Person, string, string>("SayGoodNight", (p, yourName) => $"good night {yourName}, my name is {p.Name}");
script.Eval(s);
var hi = script.Eval<string>("hi");
var night = script.Eval<string>("night");
Assert.AreEqual("hi john, my name is tom", hi);
Assert.AreEqual("good night john, my name is tom", night);
```

#### 扩展静态属性
暂只支持扩展读属性，方法名格式：{类名}_get_{属性名}
```C#
string s = @"
// 脚本中扩展静态属性
string Person_get_DefaultName() {
	return 'ABC';
}
Person.DefaultName;
";
var script = new Script();
script.Context.AddType<Person>();
Assert.AreEqual("ABC", script.Eval(s));
```

#### 扩展实例属性
暂只支持扩展读属性，方法第1个参数为该类型参数，方法名格式：get_{属性名}
```C#
string s = @"
// 脚本中扩展实例属性
string get_FullInfo(Person p) {
	var info = $'name:{p.Name},age:{p.Age}';
	return info;
}
var p = new Person('tom', 20);
// 调用脚本中扩展的实例属性
var fullInfo = p.FullInfo;
";
var script = new Script();
script.Context.AddType<Person>();
Assert.AreEqual("name:tom,age:20", script.Eval(s));
```

#### 脚本模块
接口IScriptModule定义脚本模块，集中管理变量、方法、类型等，这在自定义其他脚本语言时非常有用，比如js语言。
* 定义扩展PersonExtensions
```C#
public static class PersonExtensions
{
	// 扩展构造函数
	public static Person new_Person(string firstName, string lastName)
	{
		return new Person { Name = firstName + lastName, Age = 18 };
	}

	// 扩展静态方法
	public static Person Person_Create(string firstName, string lastName)
	{
		var name = firstName + lastName;
		return new Person { Name = name, Age = 18 };
	}

	// 扩展静态属性
	public static string Person_get_DefaultName()
	{
		return "ABC";
	}

	// 扩展实例属性
	public static string get_FullInfo(Person p)
	{
		return $"name:{p.Name},age:{p.Age}";
	}

	// 扩展实例方法
	public static string SayHi(Person p, string yourName)
	{
		return $"hi {yourName}, my name is {p.Name}";
	}
}
```
* 定义模块PersonModule
```C#
public class PersonModule : IScriptModule
{
	public object Install(BaseContext context)
	{
		context.AddType<Person>();
		context.AddFunc(typeof(PersonExtensions));
		return null;
	}

	public void Uninstall(BaseContext context)
	{
	}
}
```
* 向上下文或指定语言安装模块
```C#
// 当前上下文中安装模块
var script = new Script();
script.Context.InstallModule(new PersonModule());
// 或者指定语言安装模块
// CSharpLang.Instance.InstallModule(new PersonModule());
```
* 脚本中调用扩展
```C#
string s = @"
var p1 = new Person('张', '三');
var p2 = Person.Create('李', '四');
var hi = p1.SayHi(Person.DefaultName);
var info = p2.FullInfo;
";
script.Eval(s);
var hi = script.Eval("hi");
var info = script.Eval("info");
Assert.AreEqual("hi ABC, my name is 张三", hi);
Assert.AreEqual("name:李四,age:18", info);
```

#### 字符串模板
转化执行字符串中的脚本，性能高，适合简单模板。
* `${}`脚本块执行并将结果拼接到结果字符串中；
* `@{}`脚本块只执行，不拼接结果，常用于变量计算或者函数定义；
* `@* *@`注释块，跳过注释块内的文本；
* 换行处理：`@{} ${}`脚本块和`@* *@`注释块独占一行时（前后没有空白字符和其他内容）移除该行的换行符，否则保留；
* 转义处理：文本中可以用`\`转义`\`、`@`、`$`这三个字符，例如`\@{`输出`@{`而不是脚本块；
* 脚本块上下文已内置`output`输出流变量（`StringBuilder`类型，支持`Write`和`WriteLine`方法），提供更灵活的控制；
* 支持脚本引擎的所有语法和功能
注：脚本块中定义的变量和函数不会回写到上下文，可以调用前一个脚本块中定义的变量和函数。
```C#
string s = @"
@{
	int calcAge(DateTime birthday) {
		return DateTime.Now.Year - birthday.Year
	}
	output.Append('hello');
	for(var i=0; i<5; i++) {
		output.Append(i);
	}
	var userSex = user.Sex == 0 ? '女士' : '先生';
	//var userAge = DateTime.Now.Year - user.Birthday.Year;
	//var userAge = calcAge(user.Birthday);
}
尊敬的 ${user.Name}${userSex} 您好，祝您${calcAge(user.Birthday)}岁生日快乐！
";
// 模拟获取业务数据
var user = new { Name = "张三", Sex = 1, Birthday = new DateTime(1990, 10, 8), CreateTime = new DateTime(2026, 5, 1) };
var script = new Script();
// 注入业务数据
script.Context.SetVar("user", user);
// 转化模板
var result = script.Translate(s)?.Trim();
Console.WriteLine(result);
var expected = $"hello01234尊敬的 张三先生 您好，祝您{DateTime.Now.Year - user.Birthday.Year}岁生日快乐！";
Console.WriteLine(expected);
Assert.AreEqual(expected, result);
```

## 模板引擎
相较于**字符串模板**，`Template`模板引擎提供了更强大的功能，适合html、邮件、代码生成等复杂模板
* `${}`脚本块：执行并输出
* `@{}`和`@()`脚本块：只执行不输出
* `@`脚本行：当前行是脚本
* `@* *@`文本注释块，跳过注释块内的文本，如果注释块独占一行则会移除该行的换行符
* 换行处理：脚本块或脚本行单独占一行时移除该行的换行符，行内还有其他内容时保留换行符
* 内置`output`输出流变量，提供方法：`output.Write/output.WriteLine/output.WriteAsync/output.WriteLineAsync`
* 内置`model`模型对象，支持类似Razor引擎中的Model功能
* 内置`load`函数，加载另一个模板文件（独立渲染）：`load('head.tpl')`或者`load('item.tpl', item)`
* 内置`include`函数，包含另一个模板文件（在宿主模板中渲染，可访问宿主模板的变量）：`include('head.tpl')`，路径只能是字符串字面量，相对路径以模板文件所在目录为基准；
* 转义：`\\ \@ \$`只转义3个字符
* 支持异步渲染
* 支持预编译，`Template.Compile()`
* 支持编译模式渲染：`Template.Options.ComileMode=ECompileMode.All`
* 支持缓存：`Template.WithCache(-1, null)`
* 支持脚本引擎的所有语法和功能

#### 示例
模板：
```
@{
	DateTime getNow() {
		return DateTime.Now;
	}
	var now = getNow();
}
// created at ${now.ToString('yyyy-MM-dd')} by ${author}
using System;

@*
这里是注释块，不会输出
可以随便写
*@
namespace MyTest.Model
{
	/// <summary>
	/// ${model.Memo}
	/// </summary>
	[Table("${model.TableName}")]
	public class ${model.Name} {
	@foreach(var column in model.Columns) {
		/// <summary>
		/// ${column.Memo}
		/// </summary>
		@if (column.IsPrimaryKey) {
		[PrimaryKey]
		@}
		public ${column.TypeName} ${column.Name} { get; set; }
	@}
	}
}
```
渲染：
```C#
var template = new Template(new FileInfo("template.txt"));
// 设置为编译模式
// template.Options.CompileMode = ECompileMode.All;
// 添加变量
template.Context.SetVar("author", "Tom");
var entity = new
{
	Name = "User",
	Memo = "用户",
	TableName = "Users",
	Columns = new[]
	{
		new { Name = "Id", TypeName = "int", Memo = "主键", IsPrimaryKey = true },
		new { Name = "Name", TypeName = "string", Memo = "姓名", IsPrimaryKey = false },
	}
};
// 预编译
// template.Compile(entity.GetType());
// 渲染并返回结果
var result = template.Render(entity);
Console.WriteLine(result);
// 渲染输出到目标文件
// template.Render(entity, "result.txt");
```
输出结果：
```
// created at 2026-11-21 by Tom
using System;

namespace MyTest.Model
{
	/// <summary>
	/// 用户
	/// </summary>
	[Table("Users")]
	public class User {
		/// <summary>
		/// 主键
		/// </summary>
		[PrimaryKey]
		public int Id { get; set; }
		/// <summary>
		/// 姓名
		/// </summary>
		public string Name { get; set; }
	}
}
```

## A3模板

支持vs2022和vs2026环境，在【扩展】中搜索`AScriptToolkit`插件，点击安装即可。

对于项目中扩展名为`.as(AScript脚本文件)`和`.a3(A3模板文件)`的文件内容有着色、智能提示、补全列表功能。

A3模板分为`A3运行时文本模板`和`A3文本模板`。

语法与模板引擎语法一致，新增关键字语法：
* using 命名空间;
* parameter 参数名 [类型] [=初始值];
* context 变量名 [类型] [=初始值];

#### A3运行时文本模板

项目右键【添加】->【新建项】窗口中，选择【A3运行时文本模板】，创建一个名为`A3RuntimeTextTemplate1.a3`的文件，其【属性】->【自定义工具】为`A3FilePreprocessor`。

更改文件会自动生成一个`A3RuntimeTextTemplate1.g.cs`源代码文件，编译阶段将模板内容转化为代码形式来生成模板，提高运行时性能。

#### A3文本模板

项目右键【添加】->【新建项】窗口中，选择【A3文本模板】，创建一个名为`A3TextTemplate1.a3`的文件，其【属性】->【自定义工具】为`A3FileGenerator`。

模板中使用`parameter extension = ".html"`参数指定生成文件的扩展名。