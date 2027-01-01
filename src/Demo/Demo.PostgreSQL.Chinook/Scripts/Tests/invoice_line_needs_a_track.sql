-- Arrange
-- invoice 1: 20260206161536.sample-data.sql

-- Expect
-- the name of the violated constraint is a part of the text of the error
select 'error' as expect, 'invoice_line_track_id_fkey' as message;

-- Act
-- there is no track -1, everything else is right
insert into invoice_line (invoice_line_id, invoice_id, track_id, unit_price, quantity)
values (-1, 1, -1, 0.99, 1);
