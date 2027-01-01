-- Invoices that were saved without the state of the billing address: take it from the customer.
-- Only when the invoice was billed to the country of the customer; a state that the invoice has stays.
update invoice i
set billing_state = c.state
from customer c
where c.customer_id = i.customer_id
  and c.country = i.billing_country
  and c.state is not null
  and i.billing_state is null;
