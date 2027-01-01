
create or alter proc dbo.GetUser3
    @UserId int
as 
    
    -- the columns by name: with "select *" every new column of the table changes the contract of the procedure
    select UserId, FullName
    from dbo.Users
    where UserId = @UserId

go
