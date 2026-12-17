using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>net5.0 以上目标框架的程序集在 .NET Framework 中无法加载</para>
	/// <para>（VS 扩展运行在 .NET Framework 进程里，缺少 System.Runtime 10.0.0.0 等依赖）</para>
	/// <para>这里改用「反射加载」只读取程序集的元数据（类型名、成员签名），</para>
	/// <para>再按元数据用 Reflection.Emit 合成一个同名的运行时类型，</para>
	/// <para>这样单文件生成器与智能提示都能拿到当前项目自己定义的类型，</para>
	/// <para>两边检索出的类型保持一致</para>
	/// <para>注意：反射加载的程序集在进程内只能加载一份（同一个标识），</para>
	/// <para>因此项目重新编译之后拿到的仍然是第一次加载的元数据</para>
	/// </summary>
	public static class MetadataTypeFactory
	{
		private static readonly object _sync = new object();

		/// <summary>程序集路径 -> 反射加载的程序集</summary>
		private static readonly Dictionary<string, MetadataEntry> _assemblies =
			new Dictionary<string, MetadataEntry>(StringComparer.OrdinalIgnoreCase);

		/// <summary>程序集标识 -> 所在目录（反射加载的程序集没有 Location）</summary>
		private static readonly Dictionary<string, string> _directories =
			new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>解析依赖时的候选 dll（简单名 -> 路径）</summary>
		private static readonly List<string> _candidates = new List<string>();

		/// <summary>元数据类型 -> 合成出来的运行时类型</summary>
		private static readonly Dictionary<Type, Type> _synthesized = new Dictionary<Type, Type>();

		/// <summary>正在合成中的类型（避免循环引用）</summary>
		private static readonly HashSet<Type> _synthesizing = new HashSet<Type>();

		/// <summary>程序集名 -> 动态程序集</summary>
		private static readonly Dictionary<string, AssemblyBuilder> _builders =
			new Dictionary<string, AssemblyBuilder>(StringComparer.Ordinal);

		/// <summary>程序集名 -> 动态模块</summary>
		private static readonly Dictionary<string, ModuleBuilder> _modules =
			new Dictionary<string, ModuleBuilder>(StringComparer.Ordinal);

		/// <summary>元数据中的基本类型 -> 运行时类型</summary>
		private static readonly Dictionary<string, Type> _primitives = new Dictionary<string, Type>(StringComparer.Ordinal)
		{
			{ "System.Boolean", typeof(bool) },
			{ "System.Byte", typeof(byte) },
			{ "System.SByte", typeof(sbyte) },
			{ "System.Char", typeof(char) },
			{ "System.Decimal", typeof(decimal) },
			{ "System.Double", typeof(double) },
			{ "System.Single", typeof(float) },
			{ "System.Int32", typeof(int) },
			{ "System.UInt32", typeof(uint) },
			{ "System.Int64", typeof(long) },
			{ "System.UInt64", typeof(ulong) },
			{ "System.Int16", typeof(short) },
			{ "System.UInt16", typeof(ushort) },
			{ "System.String", typeof(string) },
			{ "System.Object", typeof(object) },
			{ "System.DateTime", typeof(DateTime) },
			{ "System.DateTimeOffset", typeof(DateTimeOffset) },
			{ "System.TimeSpan", typeof(TimeSpan) },
			{ "System.Guid", typeof(Guid) },
		};

		private static bool _resolverRegistered;

		/// <summary>最近一次合成失败的原因（排查用）</summary>
		public static string LastError { get; private set; }

		/// <summary>
		/// <para>在指定的程序集文件中按名称查找类型</para>
		/// <para>程序集无法在 .NET Framework 中加载时，用元数据合成一个同名类型</para>
		/// </summary>
		/// <param name="assemblyPath">程序集文件路径</param>
		/// <param name="fullName">类型全名（为空时按简单名查找）</param>
		/// <param name="simpleName">类型简单名</param>
		/// <param name="preferredNamespaces">优先匹配的命名空间</param>
		/// <returns>找到的类型；没有时返回 null</returns>
		public static Type ResolveType(string assemblyPath, string fullName, string simpleName,
			ICollection<string> preferredNamespaces)
		{
			return ResolveType(assemblyPath, fullName, simpleName, preferredNamespaces, false, true);
		}

		/// <summary>
		/// <para>在指定的程序集文件中按名称查找类型</para>
		/// <para>程序集无法在 .NET Framework 中加载时，用元数据合成一个同名类型</para>
		/// </summary>
		/// <param name="requireVisible">
		/// 是否要求类型的命名空间在当前文档中可见（与 C# 的 using 规则一致）
		/// </param>
		/// <param name="allowNested">是否接受嵌套类型</param>
		public static Type ResolveType(string assemblyPath, string fullName, string simpleName,
			ICollection<string> preferredNamespaces, bool requireVisible, bool allowNested)
		{
			Assembly metadata = LoadMetadata(assemblyPath);
			if (metadata == null) return null;

			Type type = FindMetadataType(metadata, fullName, simpleName, preferredNamespaces,
				requireVisible, allowNested);
			if (type == null) return null;

			return Synthesize(type);
		}

		/// <summary>
		/// 登记候选程序集（解析依赖时按简单名查找）
		/// </summary>
		/// <param name="assemblyPaths">程序集文件路径</param>
		public static void RegisterCandidates(IEnumerable<string> assemblyPaths)
		{
			if (assemblyPaths == null) return;
			EnsureResolver();
			foreach (string path in assemblyPaths)
			{
				if (string.IsNullOrEmpty(path)) continue;
				string fullPath;
				try
				{
					fullPath = Path.GetFullPath(path);
				}
				catch (Exception)
				{
					continue;
				}
				if (!File.Exists(fullPath)) continue;
				lock (_sync)
				{
					if (!_candidates.Contains(fullPath)) _candidates.Add(fullPath);
				}
			}
		}

		/// <summary>
		/// 反射加载程序集（只读取元数据，不执行代码，也不占用文件）
		/// </summary>
		/// <param name="path">程序集文件路径</param>
		/// <returns>加载到的程序集；失败时返回 null</returns>
		public static Assembly LoadMetadata(string path)
		{
			if (string.IsNullOrEmpty(path)) return null;

			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(path);
			}
			catch (Exception)
			{
				fullPath = path;
			}
			return LoadMetadataCore(fullPath);
		}

		/// <summary>
		/// 反射加载程序集的核心实现
		/// </summary>
		private static Assembly LoadMetadataCore(string fullPath)
		{
			DateTime writeTime = DateTime.MinValue;
			long length = 0;
			try
			{
				var info = new FileInfo(fullPath);
				writeTime = info.LastWriteTimeUtc;
				length = info.Length;
			}
			catch (Exception)
			{
				// 文件不存在或不可读
			}

			lock (_sync)
			{
				MetadataEntry cached;
				if (_assemblies.TryGetValue(fullPath, out cached))
				{
					if (cached.WriteTime == writeTime && cached.Length == length) return cached.Assembly;
					// 同一个标识的程序集在进程内只能反射加载一次，
					// 重新编译之后仍然使用第一次加载的元数据
					return cached.Assembly;
				}
			}

			Assembly assembly = null;
			try
			{
				byte[] bytes = File.ReadAllBytes(fullPath);
				if (bytes.Length > 0) assembly = Assembly.ReflectionOnlyLoad(bytes);
			}
			catch (Exception)
			{
				// 同一标识的程序集在进程内只能反射加载一次，
				// 已经加载过时直接复用进程里那一份
				assembly = FindLoadedMetadata(fullPath);
			}

			string directory = null;
			try
			{
				directory = Path.GetDirectoryName(fullPath);
			}
			catch (Exception)
			{
				// 忽略
			}

			lock (_sync)
			{
				_assemblies[fullPath] = new MetadataEntry
				{
					Assembly = assembly,
					WriteTime = writeTime,
					Length = length,
				};
				if (assembly != null && !string.IsNullOrEmpty(directory))
				{
					string key = GetAssemblyKey(assembly);
					if (!string.IsNullOrEmpty(key)) _directories[key] = directory;
				}
			}

			EnsureResolver();
			return assembly;
		}

		/// <summary>
		/// <para>按元数据合成一个同名的运行时类型</para>
		/// <para>属性、字段、方法都按元数据中的签名生成，方法体抛异常</para>
		/// </summary>
		/// <param name="metadataType">反射加载得到的类型</param>
		public static Type Synthesize(Type metadataType)
		{
			if (metadataType == null) return null;

			lock (_sync)
			{
				Type cached;
				if (_synthesized.TryGetValue(metadataType, out cached)) return cached;
				// 循环引用时退化成 object
				if (!_synthesizing.Add(metadataType)) return typeof(object);
			}

			try
			{
				Type result = SynthesizeCore(metadataType);
				if (result != null)
				{
					lock (_sync)
					{
						_synthesized[metadataType] = result;
					}
				}
				return result;
			}
			finally
			{
				lock (_sync)
				{
					_synthesizing.Remove(metadataType);
				}
			}
		}

		/// <summary>
		/// 合成类型的核心实现
		/// </summary>
		private static Type SynthesizeCore(Type metadataType)
		{
			Type primitive = GetPrimitive(metadataType);
			if (primitive != null) return primitive;

			if (metadataType.IsArray)
			{
				Type element = MapRuntimeType(metadataType.GetElementType());
				if (element == null) return null;
				try
				{
					return element.MakeArrayType();
				}
				catch (Exception)
				{
					return null;
				}
			}

			if (metadataType.IsEnum) return SynthesizeEnum(metadataType);
			if (metadataType.IsGenericType) return SynthesizeGeneric(metadataType);

			// 嵌套类型不合成
			string fullName = metadataType.FullName;
			if (string.IsNullOrEmpty(fullName) || fullName.IndexOf('+') >= 0) return null;

			ModuleBuilder module = GetModule(metadataType);
			if (module == null)
			{
				if (string.IsNullOrEmpty(LastError)) LastError = "取动态模块失败";
				return null;
			}

			TypeBuilder typeBuilder = module.DefineType(fullName, TypeAttributes.Public | TypeAttributes.Class);

			// 基类
			Type baseType = metadataType.BaseType;
			if (baseType != null && baseType.FullName != "System.Object")
			{
				Type mapped = MapRuntimeType(baseType);
				if (mapped != null && mapped != typeof(object) && !mapped.IsSealed && !mapped.IsInterface)
				{
					try
					{
						typeBuilder.SetParent(mapped);
					}
					catch (Exception)
					{
						// 基类无法合成时按 object 处理
					}
				}
			}

			try
			{
				typeBuilder.DefineDefaultConstructor(MethodAttributes.Public);
			}
			catch (Exception)
			{
				// 忽略
			}

			DefineProperties(typeBuilder, metadataType);
			DefineFields(typeBuilder, metadataType);
			DefineMethods(typeBuilder, metadataType);

			try
			{
				return typeBuilder.CreateType();
			}
			catch (Exception ex)
			{
				LastError = ex.ToString();
				return null;
			}
		}

		/// <summary>
		/// 生成属性（getter / setter）
		/// </summary>
		private static void DefineProperties(TypeBuilder typeBuilder, Type metadataType)
		{
			PropertyInfo[] properties;
			try
			{
				properties = metadataType.GetProperties(BindingFlags.Public | BindingFlags.Instance
					| BindingFlags.Static | BindingFlags.DeclaredOnly);
			}
			catch (Exception)
			{
				return;
			}

			foreach (PropertyInfo property in properties)
			{
				try
				{
					if (property.GetIndexParameters().Length > 0) continue;
					Type propertyType = MapRuntimeType(property.PropertyType) ?? typeof(object);
					PropertyBuilder propertyBuilder = typeBuilder.DefineProperty(property.Name,
						PropertyAttributes.None, propertyType, null);

					// 用一个私有字段保存属性值：
					// 合成类型虽然只是「形状」，但模板生成时是要真的读写属性的
					// （例如 new Order { OrderNo = '10001' }），值必须能存取
					FieldBuilder backing = typeBuilder.DefineField("_f_" + property.Name,
						propertyType, FieldAttributes.Private);

					if (property.GetGetMethod() != null)
					{
						MethodBuilder getter = typeBuilder.DefineMethod("get_" + property.Name,
							MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
							propertyType, Type.EmptyTypes);
						ILGenerator getIl = getter.GetILGenerator();
						getIl.Emit(OpCodes.Ldarg_0);
						getIl.Emit(OpCodes.Ldfld, backing);
						getIl.Emit(OpCodes.Ret);
						propertyBuilder.SetGetMethod(getter);
					}
					if (property.GetSetMethod() != null)
					{
						MethodBuilder setter = typeBuilder.DefineMethod("set_" + property.Name,
							MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
							typeof(void), new[] { propertyType });
						ILGenerator setIl = setter.GetILGenerator();
						setIl.Emit(OpCodes.Ldarg_0);
						setIl.Emit(OpCodes.Ldarg_1);
						setIl.Emit(OpCodes.Stfld, backing);
						setIl.Emit(OpCodes.Ret);
						propertyBuilder.SetSetMethod(setter);
					}
				}
				catch (Exception)
				{
					// 单个成员合成失败不影响其它成员
				}
			}
		}

		/// <summary>
		/// 生成字段
		/// </summary>
		private static void DefineFields(TypeBuilder typeBuilder, Type metadataType)
		{
			FieldInfo[] fields;
			try
			{
				fields = metadataType.GetFields(BindingFlags.Public | BindingFlags.Instance
					| BindingFlags.Static | BindingFlags.DeclaredOnly);
			}
			catch (Exception)
			{
				return;
			}

			foreach (FieldInfo field in fields)
			{
				try
				{
					Type fieldType = MapRuntimeType(field.FieldType) ?? typeof(object);
					typeBuilder.DefineField(field.Name, fieldType,
						field.IsStatic ? FieldAttributes.Public | FieldAttributes.Static : FieldAttributes.Public);
				}
				catch (Exception)
				{
					// 忽略
				}
			}
		}

		/// <summary>
		/// 生成方法（方法体抛异常，只用于识别成员）
		/// </summary>
		private static void DefineMethods(TypeBuilder typeBuilder, Type metadataType)
		{
			MethodInfo[] methods;
			try
			{
				methods = metadataType.GetMethods(BindingFlags.Public | BindingFlags.Instance
					| BindingFlags.Static | BindingFlags.DeclaredOnly);
			}
			catch (Exception)
			{
				return;
			}

			foreach (MethodInfo method in methods)
			{
				try
				{
					if (method.IsSpecialName) continue;
					if (method.IsGenericMethodDefinition) continue;

					Type returnType = MapRuntimeType(method.ReturnType) ?? typeof(void);
					ParameterInfo[] parameters = method.GetParameters();
					var parameterTypes = new Type[parameters.Length];
					for (int i = 0; i < parameters.Length; i++)
					{
						parameterTypes[i] = MapRuntimeType(parameters[i].ParameterType) ?? typeof(object);
					}

					MethodAttributes attributes = MethodAttributes.Public | MethodAttributes.HideBySig;
					if (method.IsStatic) attributes |= MethodAttributes.Static;
					MethodBuilder builder = typeBuilder.DefineMethod(method.Name, attributes,
						returnType, parameterTypes);

					ILGenerator il = builder.GetILGenerator();
					if (returnType != typeof(void))
					{
						il.Emit(OpCodes.Newobj, typeof(NotSupportedException)
							.GetConstructor(new[] { typeof(string) }));
						il.Emit(OpCodes.Throw);
					}
					else
					{
						il.Emit(OpCodes.Ret);
					}
				}
				catch (Exception)
				{
					// 忽略
				}
			}
		}

		/// <summary>
		/// 合成枚举
		/// </summary>
		private static Type SynthesizeEnum(Type metadataType)
		{
			ModuleBuilder module = GetModule(metadataType);
			if (module == null) return null;

			Type underlying = GetEnumUnderlyingType(metadataType) ?? typeof(int);
			try
			{
				EnumBuilder builder = module.DefineEnum(metadataType.FullName, TypeAttributes.Public, underlying);
				foreach (FieldInfo field in metadataType.GetFields(BindingFlags.Public | BindingFlags.Static))
				{
					object value;
					try
					{
						value = field.GetRawConstantValue();
					}
					catch (Exception)
					{
						continue;
					}
					if (value == null) continue;
					builder.DefineLiteral(field.Name, Convert.ChangeType(value, underlying));
				}
				return builder.CreateType();
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 枚举的底层类型
		/// </summary>
		private static Type GetEnumUnderlyingType(Type metadataType)
		{
			try
			{
				FieldInfo valueField = metadataType.GetField("value__",
					BindingFlags.NonPublic | BindingFlags.Instance);
				if (valueField != null)
				{
					Type mapped = GetPrimitive(valueField.FieldType);
					if (mapped != null) return mapped;
				}
			}
			catch (Exception)
			{
				// 忽略
			}
			return typeof(int);
		}

		/// <summary>
		/// 合成泛型类型（泛型参数逐个映射）
		/// </summary>
		private static Type SynthesizeGeneric(Type metadataType)
		{
			Type definition = metadataType.GetGenericTypeDefinition();
			Type runtimeDefinition = GetRuntimeGenericDefinition(definition);
			if (runtimeDefinition == null) return null;

			Type[] arguments = metadataType.GetGenericArguments();
			var mapped = new Type[arguments.Length];
			for (int i = 0; i < arguments.Length; i++)
			{
				mapped[i] = MapRuntimeType(arguments[i]) ?? typeof(object);
			}
			try
			{
				return runtimeDefinition.MakeGenericType(mapped);
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 元数据类型 -> 运行时类型
		/// </summary>
		private static Type MapRuntimeType(Type metadataType)
		{
			if (metadataType == null) return null;

			Type primitive = GetPrimitive(metadataType);
			if (primitive != null) return primitive;

			if (metadataType.IsArray)
			{
				Type element = MapRuntimeType(metadataType.GetElementType());
				if (element == null) return null;
				try
				{
					return element.MakeArrayType();
				}
				catch (Exception)
				{
					return null;
				}
			}

			if (metadataType.IsGenericType)
			{
				Type definition = metadataType.GetGenericTypeDefinition();
				Type runtimeDefinition = GetRuntimeGenericDefinition(definition);
				if (runtimeDefinition == null) return null;

				Type[] arguments = metadataType.GetGenericArguments();
				var mapped = new Type[arguments.Length];
				for (int i = 0; i < arguments.Length; i++)
				{
					mapped[i] = MapRuntimeType(arguments[i]) ?? typeof(object);
				}
				try
				{
					return runtimeDefinition.MakeGenericType(mapped);
				}
				catch (Exception)
				{
					return null;
				}
			}

			// 框架里的类型直接取（泛型类型也在其中）
			try
			{
				Type runtime = Type.GetType(metadataType.FullName, false);
				if (runtime != null && !runtime.IsGenericType) return runtime;
			}
			catch (Exception)
			{
				// 忽略
			}

			// 项目自己定义的类型：按元数据合成
			return Synthesize(metadataType);
		}

		/// <summary>
		/// 取运行时对应的泛型定义（例如 List`1 -> List&lt;&gt;）
		/// </summary>
		private static Type GetRuntimeGenericDefinition(Type definition)
		{
			string fullName = definition.FullName;
			if (string.IsNullOrEmpty(fullName)) return null;
			try
			{
				Type runtime = Type.GetType(fullName, false);
				if (runtime != null && runtime.IsGenericTypeDefinition) return runtime;
			}
			catch (Exception)
			{
				// 忽略
			}
			return null;
		}

		/// <summary>
		/// 元数据中的基本类型对应的运行时类型
		/// </summary>
		private static Type GetPrimitive(Type metadataType)
		{
			string fullName = metadataType.FullName;
			if (string.IsNullOrEmpty(fullName)) return null;
			Type result;
			return _primitives.TryGetValue(fullName, out result) ? result : null;
		}

		/// <summary>
		/// 取动态程序集与模块
		/// </summary>
		private static ModuleBuilder GetModule(Type metadataType)
		{
			string name;
			try
			{
				name = metadataType.Assembly.GetName().Name;
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(name)) return null;

			lock (_sync)
			{
				ModuleBuilder module;
				if (_modules.TryGetValue(name, out module)) return module;

				try
				{
					AssemblyBuilder builder = AppDomain.CurrentDomain.DefineDynamicAssembly(
						new AssemblyName(name + ".Metadata"), AssemblyBuilderAccess.Run);
					module = builder.DefineDynamicModule(name + ".Metadata");
					_builders[name] = builder;
					_modules[name] = module;
					return module;
				}
				catch (Exception ex)
				{
					LastError = ex.ToString();
					return null;
				}
			}
		}

		/// <summary>
		/// 在反射加载的程序集中按名称查找类型
		/// </summary>
		private static Type FindMetadataType(Assembly metadata, string fullName, string simpleName,
			ICollection<string> preferredNamespaces, bool requireVisible, bool allowNested)
		{
			Type[] types = GetMetadataTypes(metadata);
			if (types == null) return null;

			if (!string.IsNullOrEmpty(fullName))
			{
				foreach (Type type in types)
				{
					if (type == null) continue;
					if (string.Equals(type.FullName, fullName, StringComparison.Ordinal)) return type;
				}
				return null;
			}

			if (string.IsNullOrEmpty(simpleName)) return null;

			var candidates = new List<Type>();
			foreach (Type type in types)
			{
				if (type == null) continue;
				string name = type.Name;
				int tick = name.IndexOf('`');
				if (tick > 0) name = name.Substring(0, tick);
				if (!string.Equals(name, simpleName, StringComparison.Ordinal)) continue;
				candidates.Add(type);
			}
			if (candidates.Count == 0) return null;

			if (requireVisible)
			{
				// 只接受命名空间可见的类型（与 C# 的 using 规则一致）
				List<Type> visible = new List<Type>();
				foreach (Type type in candidates)
				{
					if (!IsNamespaceVisible(type, preferredNamespaces)) continue;
					visible.Add(type);
				}
				if (visible.Count == 0) return null;
				candidates = visible;
			}

			if (!allowNested)
			{
				// 嵌套类型（FullName 里带 '+'）优先级最低：
				// 例如 Razor 里的 SpecializedCollections+Empty+List<T> 会遮蔽 System.Collections.Generic.List<T>
				List<Type> topLevel = new List<Type>();
				foreach (Type type in candidates)
				{
					if (IsNestedType(type)) continue;
					topLevel.Add(type);
				}
				if (topLevel.Count == 0) return null;
				candidates = topLevel;
			}

			if (candidates.Count == 1) return candidates[0];

			if (preferredNamespaces != null)
			{
				foreach (string ns in preferredNamespaces)
				{
					if (string.IsNullOrEmpty(ns)) continue;
					foreach (Type type in candidates)
					{
						string typeNamespace = type.Namespace;
						if (typeNamespace == null) continue;
						if (string.Equals(typeNamespace, ns, StringComparison.Ordinal)
							|| typeNamespace.StartsWith(ns + ".", StringComparison.Ordinal))
						{
							return type;
						}
					}
				}
			}
			return candidates[0];
		}

		/// <summary>
		/// 是否是嵌套类型（FullName 里带 '+'）
		/// </summary>
		private static bool IsNestedType(Type type)
		{
			string full = type?.FullName;
			return full != null && full.IndexOf('+') >= 0;
		}

		/// <summary>
		/// 类型的命名空间在当前文档中是否可见（与 C# 的 using 规则一致）
		/// </summary>
		private static bool IsNamespaceVisible(Type type, ICollection<string> preferredNamespaces)
		{
			if (type == null) return false;
			if (preferredNamespaces == null || preferredNamespaces.Count == 0) return true;
			string ns = type.Namespace;
			if (string.IsNullOrEmpty(ns)) return true;
			foreach (string preferred in preferredNamespaces)
			{
				if (string.IsNullOrEmpty(preferred)) continue;
				if (string.Equals(ns, preferred, StringComparison.Ordinal)) return true;
				if (ns.StartsWith(preferred + ".", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>在进程内查找已经反射加载过的同一份程序集</para>
		/// <para>同一个标识的程序集只能反射加载一次，重新反射加载会抛出异常，</para>
		/// <para>这时复用进程里已经加载的那一份</para>
		/// </summary>
		private static Assembly FindLoadedMetadata(string path)
		{
			string name;
			try
			{
				name = Path.GetFileNameWithoutExtension(path);
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(name)) return null;

			try
			{
				foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
				{
					if (loaded == null) continue;
					try
					{
						if (!string.Equals(loaded.GetName().Name, name, StringComparison.OrdinalIgnoreCase)) continue;
					}
					catch (Exception)
					{
						continue;
					}
					return loaded;
				}
			}
			catch (Exception)
			{
				// 忽略
			}
			return null;
		}

		/// <summary>
		/// 取得程序集中的类型（部分加载失败时取已加载的部分）
		/// </summary>
		private static Type[] GetMetadataTypes(Assembly metadata)
		{
			try
			{
				return metadata.GetTypes();
			}
			catch (ReflectionTypeLoadException ex)
			{
				return new List<Type>(ex.Types ?? new Type[0]).FindAll(t => t != null).ToArray();
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 注册反射加载时的依赖解析
		/// </summary>
		private static void EnsureResolver()
		{
			if (_resolverRegistered) return;
			try
			{
				AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += OnReflectionOnlyResolve;
				_resolverRegistered = true;
			}
			catch (Exception)
			{
				// 注册失败时依赖只能靠默认探测
			}
		}

		/// <summary>
		/// 解析反射加载时缺少的依赖程序集
		/// </summary>
		private static Assembly OnReflectionOnlyResolve(object sender, ResolveEventArgs args)
		{
			if (args == null || string.IsNullOrEmpty(args.Name)) return null;

			string simpleName;
			try
			{
				simpleName = new AssemblyName(args.Name).Name;
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(simpleName)) return null;

			// 1、请求方所在目录
			string directory = null;
			lock (_sync)
			{
				string key = args.RequestingAssembly != null ? GetAssemblyKey(args.RequestingAssembly) : null;
				if (!string.IsNullOrEmpty(key)) _directories.TryGetValue(key, out directory);
			}
			Assembly assembly = LoadFromDirectory(directory, simpleName);
			if (assembly != null) return assembly;

			// 2、.NET Framework 自身的程序集（System.Runtime 等）
			// 必须在候选程序集之前：引用程序集目录里的 System.Runtime 只是转发用的外壳，
			// 反射加载时用它会导致类型加载失败
			assembly = LoadFromDirectory(GetRuntimeDirectory(), simpleName);
			if (assembly != null) return assembly;

			// 3、登记的候选程序集
			List<string> candidates;
			lock (_sync)
			{
				candidates = new List<string>(_candidates);
			}
			foreach (string path in candidates)
			{
				string name;
				try
				{
					name = Path.GetFileNameWithoutExtension(path);
				}
				catch (Exception)
				{
					continue;
				}
				if (!string.Equals(name, simpleName, StringComparison.OrdinalIgnoreCase)) continue;
				Assembly loaded = LoadMetadata(path);
				if (loaded != null) return loaded;
			}

			return null;
		}

		/// <summary>
		/// 从指定目录反射加载同名程序集（从字节加载，不占用文件）
		/// </summary>
		private static Assembly LoadFromDirectory(string directory, string simpleName)
		{
			if (string.IsNullOrEmpty(directory)) return null;
			string path;
			try
			{
				path = Path.Combine(directory, simpleName + ".dll");
			}
			catch (Exception)
			{
				return null;
			}
			if (!File.Exists(path)) return null;

			try
			{
				return LoadMetadataCore(path);
			}
			catch (Exception)
			{
				// 加载失败（同一标识已经加载过等）时忽略
				return null;
			}
		}

		/// <summary>
		/// .NET Framework 运行时目录
		/// </summary>
		private static string GetRuntimeDirectory()
		{
			try
			{
				return System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 程序集标识
		/// </summary>
		private static string GetAssemblyKey(Assembly assembly)
		{
			if (assembly == null) return null;
			try
			{
				return assembly.FullName ?? assembly.GetName().Name;
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 反射加载的程序集缓存项
		/// </summary>
		private sealed class MetadataEntry
		{
			/// <summary>反射加载到的程序集（失败时为 null）</summary>
			public Assembly Assembly { get; set; }

			/// <summary>加载时的文件修改时间</summary>
			public DateTime WriteTime { get; set; }

			/// <summary>加载时的文件大小</summary>
			public long Length { get; set; }
		}
	}
}
