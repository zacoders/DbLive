-- Act / Assert

-- Actual
select dbo.ufnGetAccountingEndDate()

select assert = 'rows-with-schema'

-- Expected: the function has a fixed date, the last value of datetime before 2004-07-01
select convert(datetime, '2004-06-30 23:59:59.997')
