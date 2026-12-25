
-- Changes the quantity of an invoice line, and the total of its invoice.
create or replace procedure change_quantity(p_invoice_line_id int, p_quantity int)
language plpgsql
as
$$
declare
    v_invoice_id int;
begin
    if p_quantity <= 0 then
        raise exception 'quantity must be positive';
    end if;

    -- Lock the invoice before its line: sessions that change lines of one invoice go one after another,
    -- so the sum below includes what the other sessions have changed.
    select i.invoice_id into v_invoice_id
    from invoice_line il
        join invoice i on i.invoice_id = il.invoice_id
    where il.invoice_line_id = p_invoice_line_id
    for update of i;

    update invoice_line
    set quantity = p_quantity
    where invoice_line_id = p_invoice_line_id;

    update invoice
    set total = (select sum(il.quantity * il.unit_price) from invoice_line il where il.invoice_id = v_invoice_id)
    where invoice_id = v_invoice_id;
end;
$$;
