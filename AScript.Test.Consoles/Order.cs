using System;

namespace AScript.Test.Consoles
{
	/// <summary>
	/// 订单
	/// </summary>
	public class Order
	{
		/// <summary>
		/// 订单号
		/// </summary>
		public string OrderNo { get; set; }
		/// <summary>
		/// 用户名
		/// </summary>
		public string UserName { get; set; }
		/// <summary>
		/// 商品数量
		/// </summary>
		public int ProductCount { get; set; }
		/// <summary>
		/// 总金额
		/// </summary>
		public decimal Amount { get; set; }
		/// <summary>
		/// 创建时间
		/// </summary>
		public DateTime Created { get; set; }
	}
}
