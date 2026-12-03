using System;
using System.Runtime.CompilerServices;

namespace AScript
{
	public class Variable
	{
		private object _object;
		private Type _type;

		public Type Type => _type;
		public string Name { get; private set; }
		public int Modifier { get; set; }

		public Variable(string name)
		{
			this.Name = name;
		}
		public Variable(string name, object value, Type type) : this(name)
		{
			Set(value, type);
		}
		public Variable(string name, object value, Type type, int modifier) : this(name, value, type)
		{
			this.Modifier = modifier;
		}

		public void ThrowIfReadOnly()
		{
			Modifiers.ThrowIfReadOnly(this.Name, this.Modifier);
		}

		public Variable Set(object value)
		{
			return Set(value, null);
		}

		public Variable Set(object value, bool throwIfReadOnly)
		{
			return Set(value, null, throwIfReadOnly);
		}

		public Variable Set(object value, Type type)
		{
			_object = value;
			_type = type ?? value?.GetType() ?? typeof(object);
			return this;
		}

		public Variable Set(object value, Type type, bool throwIfReadOnly)
		{
			if (throwIfReadOnly) ThrowIfReadOnly();
			return Set(value, type);
		}

		public Variable SetModifier(int modifier)
		{
			this.Modifier = modifier;
			return this;
		}

		public object Get()
		{
			return _object;
		}
	}
}
