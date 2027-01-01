-- Arrange
declare @OrderItems sales.SaveOrder_OrderItems -- no items: the order itself is what is missing

-- Expect
-- The error of the act, stated before it: nothing after the error runs. "message" is a part of the text of the error.
select 'error' as expect, 'The order to save does not exist.' as message

-- Act
exec sales.SaveOrder
    @OrderId = -1
  , @CustomerId = 101
  , @OrderDate = '2026-01-01'
  , @TotalAmount = 0
  , @Status = 'Pending'
  , @OrderItems = @OrderItems
