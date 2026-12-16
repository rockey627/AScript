
// 自定义订单标记：商品数量大于2，并且金额大于100元
bool customFlag(Order order) {
	return order.ProductCount > 2 && order.Amount > 100;
}
	
var now = DateTime.Now;
	
// 按创建时间降序
orders = orders.OrderByDescending(a => a.Created).ToList();

// 计算商品总数量和总金额
int productTotal = 0;
decimal amountTotal = 0;
foreach(var item in orders) {
	productTotal += item.ProductCount;
	amountTotal += item.Amount;
}