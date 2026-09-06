namespace OrderSystem;

public class OrderController
{
    private readonly OrderService _service;

    public OrderController(OrderService service)
    {
        _service = service;
    }

    public void CreateOrder(int customerId, string status)
    {
        _service.CreateOrder(customerId, status);
    }
}
