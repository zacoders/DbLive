-- Every phone is moved as the primary one, also a phone that two persons share. A person without a phone gets no row.
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId > 1000;

-- Assert
select 'rows-unordered' as assert;

select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 1001, '+1-202-555-0101', 1 )
	, ( 1003, '+1-202-555-0101', 1 )
	, ( 1004, '+1-202-555-0104', 1 )
) v ( PersonId, PhoneNumber, IsPrimary );
