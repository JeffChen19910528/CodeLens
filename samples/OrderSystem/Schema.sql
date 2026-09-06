CREATE TABLE dbo.Customers
(
    CustomerId INT PRIMARY KEY,
    Name VARCHAR(100)
);
GO

CREATE TABLE dbo.Orders
(
    OrderId INT PRIMARY KEY,
    CustomerId INT NOT NULL,
    Status VARCHAR(20),
    FOREIGN KEY (CustomerId) REFERENCES dbo.Customers(CustomerId)
);
GO

CREATE PROCEDURE dbo.CreateOrder
    @CustomerId INT,
    @Status VARCHAR(20)
AS
BEGIN
    INSERT INTO dbo.Orders (CustomerId, Status) VALUES (@CustomerId, @Status);
END
GO

CREATE PROCEDURE dbo.GetOrdersForCustomer
    @CustomerId INT
AS
BEGIN
    SELECT OrderId, Status FROM dbo.Orders WHERE CustomerId = @CustomerId;
END
GO
