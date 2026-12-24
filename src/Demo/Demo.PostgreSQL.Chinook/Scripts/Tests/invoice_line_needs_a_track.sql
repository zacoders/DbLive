
-- Expect
-- the name of the violated constraint is a part of the text of the error
select 'error' as expect, 'invoice_line_track_id_fkey' as message;

-- Act
insert into invoice_line (invoice_line_id, invoice_id, track_id, unit_price, quantity)
values (-1, 1, -1, 0.99, 1);
