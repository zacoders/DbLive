-- Arrange
-- invoice line 1: 20260206161536.sample-data.sql

-- Expect
-- The error of the act, stated before it: nothing after the error runs. "message" is a part of the text of the error.
select 'error' as expect, 'quantity must be positive' as message;

-- Act
call change_quantity(1, 0);
