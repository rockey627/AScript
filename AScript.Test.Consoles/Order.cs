using System;

namespace AScript.Test.Consoles
{
	public class Order
	{
		public string OrderNo { get; set; }
		public string UserName { get; set; }
		public int ProductCount { get; set; }
		public decimal Amount { get; set; }
		public DateTime Created { get; set; }
	}
}
