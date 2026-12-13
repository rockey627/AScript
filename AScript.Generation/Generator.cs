using AScript.Nodes;
using AScript.Readers;
using AScript.TokenHandlers;
using System;
using System.IO;

namespace AScript.Generation
{
	public class Generator
	{
		private readonly object _source;
		private readonly bool _isTemplate;

		public GenerateOptions Options { get; private set; } = new GenerateOptions();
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
		}
		public Generator(ScriptContext context, Stream source, bool isTemplate)
		{
			this.Context = context;
			_source = source;
			_isTemplate = isTemplate;
		}
		public Generator(ScriptContext context, FileInfo source, bool isTemplate)
		{
			this.Context = context;
			_source = source;
			_isTemplate = isTemplate;
		}
		public Generator(ScriptContext context, ITreeNode source)
		{
			this.Context = context;
			_source = source;
		}

		private ITreeNode BuildNode()
		{
			if (_source is ITreeNode node) return node;
			BuildOptions options = null;
			var context = this.Context;
			if (_isTemplate)
			{
				context = new ScriptContext(this.Context);
				context.AddTokenHandler("using", TemplateUsingTokenHandler.Instance);
				context.AddTokenHandler("context", TemplateContextTokenHandler.Instance);
				context.AddTokenHandler("parameter", TemplateParameterTokenHandler.Instance);
				string baseDirectory = _source is FileInfo file2 ? file2.DirectoryName : null;
				options = new BuildOptions(Script.DefaultOptions)
				{
					CreateFullTreeNode = true,
					TokenReaderFunc = (stream2, autoDisposeStream) => new TemplateTokenReader(stream2, autoDisposeStream)
					{
						OutputVar = Template.DefaultOptions.OutputVar,
						OutputMethod = Template.Method_Output_Write,
						IncludeMethod = Template.DefaultOptions.IncludeMethod,
						BaseDirectory = baseDirectory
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
			string namespace0 = this.Options.Namespace;
			if (string.IsNullOrEmpty(namespace0))
			{
				namespace0 = "AGenerator.Generated";
			}
			string className = this.Options.ClassName;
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
				// 输出node中的using命名空间
				node = SearchAndWriteTemplateUsingNodes(writer, node);
				writer.WriteLine();
				// 命名空间
				writer.Write("namespace ");
				writer.WriteLine(namespace0);
				writer.WriteLine("{");
				// 类名
				writer.Write("\tpublic partial class ");
				writer.WriteLine(className);
				writer.WriteLine("\t{");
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
				var visitor = new GenerateVisitor(this, writer) { Indentation = "\t\t" };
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

		private ITreeNode SearchAndWriteTemplateUsingNodes(TextWriter writer, ITreeNode node)
		{
			if (node == null) return null;
			if (node is TemplateUsingNode templateUsingNode)
			{
				writer.Write("using ");
				writer.Write(templateUsingNode.Namespace);
				writer.WriteLine(";");
				return null;
			}
			if (node is OperatorNode operatorNode && operatorNode.Name == ";")
			{
				operatorNode.Left = SearchAndWriteTemplateUsingNodes(writer, operatorNode.Left);
				operatorNode.Right = SearchAndWriteTemplateUsingNodes(writer, operatorNode.Right);
				if (operatorNode.Left == null && operatorNode.Right == null) return null;
			}
			return node;
		}
	}
}
