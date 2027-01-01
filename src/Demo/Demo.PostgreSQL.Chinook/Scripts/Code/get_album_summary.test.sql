-- Arrange
-- album 1 with 10 tracks, and 10 invoice lines that sell one of them for 0.99 each: 20260206161536.sample-data.sql

-- Act / Assert
select * from get_album_summary(1);

select 'rows-with-schema' as assert;

-- Expected: the types too, count() and sum() of an int return bigint
select 1 as album_id
	 , 'For Those About To Rock We Salute You' as album_title
	 , 'AC/DC' as artist_name
	 , cast(10 as bigint) as tracks_count
	 , cast(10 as bigint) as sold_quantity
	 , cast(9.90 as numeric) as total_amount -- 10 * 0.99
