using AScript.Generation.TokenHandlers;
using AScript.Nodes;
using AScript.Readers;
using AScript.TokenHandlers;
using System;
using System.Collections.Generic;
using System.IO;

namespace AScript.Generation
{
	public class Generator
	{
		private readonly object _source;
		private readonly bool _isTemplate;

		public string Namespace { get; set; }
		public string ClassName { get; set; }
		public string MethodName { get; set; }
		public object MethodReturnType { get; set; }
		public int? MaxTextLengthForToken { get; set; }

		private readonly HashSet<string> _Using = new HashSet<string>();
		private readonly Dictionary<string, GenerateVariable> _MethodParameters = new Dictionary<string, GenerateVariable>();
		private readonly Dictionary<string, GenerateVariable> _ContextVariables = new Dictionary<string, GenerateVariable>();

		public HashSet<string> Using => _Using;
		public Dictionary<string, GenerateVariable> ContextVariables => _ContextVariables;
		public Dictionary<string, GenerateVariable> MethodParameters => _MethodParameters;

		public ScriptContext Context { get; private set; }
		public object Source => _source;
		public bool IsTemplate => _isTemplate;

		public Generator(string source, bool isTemplate) : this(new ScriptContext(), source, isTemplate) { }
		public Generator(Stream source, bool isTemplate) : this(new ScriptContext(), source, isTemplate) { }
		public Generator(FileInfo source, bool isTemplate) : this(new ScriptContext(), source, isTemplate) { }
		public Generator(ITreeNode source) : this(new ScriptContext(), source) { }
		public Generator(ScriptContext context, string source, bool isTemplate)
		{
			this.Context = context;
			_source = source;
			_isTemplate = isTemplate;
			Init();

		}
		public Generator(ScriptContext context, Stream source, bool isTemplate)
		{
			this.Context = context;
			_source = source;
			_isTemplate = isTemplate;
			Init();
		}
		public Generator(ScriptContext context, FileInfo source, bool isTemplate)
		{
			this.Context = context;
			_source = source;
			_isTemplate = isTemplate;
			Init();
		}
		public Generator(ScriptContext context, ITreeNode source)
		{
			this.Context = context;
			_source = source;
			Init();
		}

		private void Init()
		{
			if (_isTemplate)
			{
				this.MethodName = "Render";
				AddMethodParameter(Template.DefaultOptions.ModelVar, "dynamic");
				AddMethodParameter(Template.DefaultOptions.OutputVar, "System.IO.TextWriter");
			}
			else
			{
				this.MethodName = "Eval";
			}
		}

		public bool IsMethodReturnVoid()
		{
			return this.MethodReturnType == null
				|| (this.MethodReturnType is string s && s == "void")
				|| (this.MethodReturnType is Type t && t == typeof(void));
		}

		public void AddUsing(string usingNamespace)
		{
			_Using.Add(usingNamespace);
		}

		public void AddContextVariable(string name, object type)
		{
			_ContextVariables[name] = new GenerateVariable(type);
		}

		public void AddContextVariable(string name, object type, string defaultValue)
		{
			_ContextVariables[name] = new GenerateVariable(type, defaultValue);
		}

		public void AddContextVariable(string name, object type, ITreeNode defaultValue)
		{
			_ContextVariables[name] = new GenerateVariable(type, defaultValue);
		}

		public void AddMethodParameter(string name, object type)
		{
			_MethodParameters[name] = new GenerateVariable(type);
		}

		public void AddMethodParameter(string name, object type, string defaultValue)
		{
			_MethodParameters[name] = new GenerateVariable(type, defaultValue);
		}

		public void AddMethodParameter(string name, object type, ITreeNode defaultValue)
		{
			_MethodParameters[name] = new GenerateVariable(type, defaultValue);
		}

		private ITreeNode BuildNode()
		{
			if (_source is ITreeNode node) return node;
			BuildOptions options = null;
			var context = new ScriptContext(this.Context);
			context.AddTokenHandler("using", new GenerateUsingTokenHandler(_Using));
			context.AddTokenHandler("context", new GenerateContextTokenHandler(_ContextVariables));
			context.AddTokenHandler("parameter", new GenerateParameterTokenHandler(_MethodParameters));
			if (_isTemplate)
			{
				string baseDirectory = _source is FileInfo file2 ? file2.DirectoryName : null;
				options = new BuildOptions(Script.DefaultOptions)
				{
					CreateFullTreeNode = true,
					TokenReaderFunc = (stream2, autoDisposeStream) => new TemplateTokenReader(stream2, autoDisposeStream)
					{
						OutputVar = Template.DefaultOptions.OutputVar,
						OutputMethod = Template.Method_Output_Write,
						IncludeMethod = Template.DefaultOptions.IncludeMethod,
						BaseDirectory = baseDirectory,
						MaxTextLengthForToken = this.MaxTextLengthForToken ?? Template.DefaultOptions.MaxTextLengthForToken ?? 0
					}
				};
			}
			if (_source is string s) return Script.BuildNode(null, context, options, s);
			if (_source is Stream stream) return Script.BuildNode(null, context, options, stream);
			if (_source is FileInfo file) return Script.BuildNode(null, context, options, file.OpenRead());
			throw new Exception($"unsupport source '{_source.GetType()}'");
		}

		public string Generate()
		{
			var writer = new StringWriter();
			Generate(writer);
			return writer.ToString();
		}

		public void Generate(TextWriter writer)
		{
			string namespace0 = this.Namespace;
			if (string.IsNullOrEmpty(namespace0))
			{
				namespace0 = "AScript.Generation.Generated";
			}
			string className = this.ClassName;
			if (string.IsNullOrEmpty(className))
			{
				int hashCode = this.GetHashCode();
				if (hashCode > 0)
				{
					className = "GeneratedClass_" + hashCode;
				}
				else
				{
					className = "GeneratedClass__" + (-hashCode);
				}
			}
			try
			{
				var node = BuildNode();
				// 输出开始
				// using
				writer.WriteLine("using System;");
				writer.WriteLine("using System.Collections.Generic;");
				writer.WriteLine("using System.Linq;");
				// 输出node中的using命名空间
				if (_Using != null && _Using.Count > 0)
				{
					_Using.Remove("System");
					_Using.Remove("System.Collections.Generic");
					_Using.Remove("System.Linq");
					foreach (var item in _Using)
					{
						writer.Write("using ");
						writer.Write(item);
						writer.WriteLine(";");
					}
				}
				writer.WriteLine();
				// 命名空间
				writer.Write("namespace ");
				writer.WriteLine(namespace0);
				writer.WriteLine("{");
				// 类名
				writer.Write("\tpublic partial class ");
				writer.WriteLine(className);
				writer.WriteLine("\t{");

				// 输出源码
				var visitor = new GenerateVisitor(this, writer) { Indentation = "\t\t" };

				// 参数变量
				if (_MethodParameters != null && _MethodParameters.Count > 0)
				{
					foreach (var item in _MethodParameters)
					{
						// public {type} {var} { get; private set; }
						WriteParameterDefine(writer, item.Key, GenerateTypes.GetTypeName(item.Value.Type));
					}
					writer.WriteLine();
				}
				// 上下文变量
				if (_ContextVariables != null && _ContextVariables.Count > 0)
				{
					foreach (var item in _ContextVariables)
					{
						// public {type} {var} { get; set; }
						WriteFieldDefine(writer, visitor, item.Key, item.Value);
					}
					writer.WriteLine();
				}

				// Context属性：public ScriptContext Context { get; private set; }
				//writer.WriteLine("\t\tpublic ScriptContext Context { get; private set; }");
				writer.WriteLine("\t\tpublic IDictionary<string, object> Context { get; set; }");
				writer.WriteLine();

				// 构造函数：public xxx() : this(new ScriptContext()) { }
				//writer.Write("\t\tpublic ");
				//writer.Write(className);
				//writer.WriteLine("() : this(new ScriptContext()) { }");
				//// 构造函数：public xxx(ScriptContext context) { this.Context = context; }
				//writer.Write("\t\tpublic ");
				//writer.Write(className);
				//writer.WriteLine("(ScriptContext context)");
				//writer.WriteLine("\t\t{");
				//writer.WriteLine("\t\t\tthis.Context = context;");
				//writer.WriteLine("\t\t}");
				//writer.WriteLine();

				// 输出源码
				visitor.Generate(node);

				// 输出结束
				writer.WriteLine("\t}");
				writer.WriteLine("}");
			}
			finally
			{
				writer.Dispose();
			}
		}

		/// <summary>
		/// 输出字段定义：public Type Variable { get; private set; }
		/// </summary>
		private static void WriteParameterDefine(TextWriter writer, string name, string type)
		{
			writer.Write("\t\t");
			writer.Write("public ");
			writer.Write(type);
			writer.Write(" ");
			writer.Write(name);
			writer.WriteLine(" { get; private set; }");
		}

		/// <summary>
		/// 输出字段定义：public Type Variable { get; set; } = defaultValue;
		/// </summary>
		private static void WriteFieldDefine(TextWriter writer, GenerateVisitor visitor, string name, GenerateVariable variable)
		{
			writer.Write("\t\t");
			writer.Write("public ");
			writer.Write(GenerateTypes.GetTypeName(variable.Type));
			writer.Write(" ");
			writer.Write(name);
			writer.Write(" { get; set; }");
			if (variable.Value is ITreeNode node)
			{
				// 初始化值为节点，由生成器输出节点内容
				writer.Write(" = ");
				visitor.WriteNode(node);
				writer.WriteLine(";");
			}
			else if (variable.Value is string value && !string.IsNullOrEmpty(value))
			{
				writer.Write(" = ");
				writer.Write(value);
				writer.WriteLine(";");
			}
			else
			{
				writer.WriteLine();
			}
		}
	}
}
