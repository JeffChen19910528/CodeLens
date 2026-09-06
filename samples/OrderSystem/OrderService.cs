namespace OrderSystem;

public class OrderService
{
    private readonly IOrderRepository _repository;

    public OrderService(IOrderRepository repository)
    {
        _repository = repository;
    }

    public void CreateOrder(int customerId, string status)
    {
        _repository.Insert(customerId, status);
    }
}
