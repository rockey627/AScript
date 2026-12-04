using System;
using System.Threading;

namespace AScript
{
	public readonly struct CacheItem<T>
	{
		public readonly Timer Timer;
		public readonly string Version;
		public readonly T Value;

		public CacheItem(Timer timer, string version, T value)
		{
			this.Timer = timer;
			this.Version = version;
			this.Value = value;
		}
	}
}
