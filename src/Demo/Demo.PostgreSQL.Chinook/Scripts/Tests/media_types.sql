-- Arrange
-- the media types: 20260206161536.sample-data.sql

-- Act / Assert
select media_type_id, name from media_type;

-- Without "order by" the server may return the rows in any order.
select 'rows-unordered' as assert;

select *
from (
    values (5, 'AAC audio file')
         , (4, 'Purchased AAC audio file')
         , (3, 'Protected MPEG-4 video file')
         , (2, 'Protected AAC audio file')
         , (1, 'MPEG audio file')
) as t ( media_type_id, name );
