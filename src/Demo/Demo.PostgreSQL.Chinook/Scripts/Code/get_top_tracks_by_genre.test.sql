-- Arrange
-- the tracks of genre 8, Reggae, and the invoice lines that sell them: 20260206161536.sample-data.sql

-- Act / Assert

-- Actual
select * from get_top_tracks_by_genre(8, 3);

select 'rows' as assert;

-- Expected: the tracks sold twice first, though their ids are not the lowest
with cte_result ( track_id, track_name, total_quantity, total_amount ) 
as (
		  select 298, 'A Cor Do Sol', 2, 1.98 -- sold twice: 2 * 0.99
union all select 3048, 'C''est La Vie', 2, 1.98
union all select 285, 'Soldado Da Paz', 1, 0.99 -- the lowest id of the tracks sold once
)
select *
from cte_result
order by total_quantity desc, track_id;
