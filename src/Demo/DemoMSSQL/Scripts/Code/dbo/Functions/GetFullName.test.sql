-- Act / Assert

-- Actual
select dbo.GetFullName('first', 'last')

select assert = 'rows-with-schema'

-- Expected: the type too, the function returns nvarchar(255)
select cast('first last' as nvarchar(255))
