(() => {
  // Mirror server rounding for display only. SQL writes always use the order and bill under lock.
  function scaled(raw, places) {
    const [whole, fraction = ''] = String(raw || '0').split('.');
    if (!/^\d+$/.test(whole) || !/^\d*$/.test(fraction) || fraction.length > places || whole.length > 14) return 0n;
    return BigInt(whole + fraction.padEnd(places, '0'));
  }
  const money = cents => (Number(cents) / 100).toLocaleString('en-US', {minimumFractionDigits:2,maximumFractionDigits:2});
  for (const form of document.querySelectorAll('form.receive')) {
    const field = name => form.elements.namedItem(name);
    const {currency, price, before, cost} = form.dataset;
    const invoice = form.querySelector('.new-bill');
    function refresh() {
      const create = field('Bill').selectedIndex === 0;
      invoice.hidden = invoice.disabled = !create;
      form.querySelector('.existing').hidden = create;
      const qty = scaled(field('Quantity').value,3);
      const amount = qty ? ((scaled(before,3)+qty)*scaled(price,4)+50000n)/100000n-scaled(cost,2) : 0n;
      form.querySelector('.total').textContent = 'Delivery · '+currency+' '+money(amount);
      field('InvoiceNumber').required = create;
      field('InvoiceTotal').placeholder = currency+' '+money(amount);
      const partial = field('Settlement').value === 'Partial';
      const full = field('Settlement').value === 'Full';
      field('PaidNow').disabled = field('PaidNow').closest('label').hidden = !partial;
      field('PaidNow').required = partial;
      field('Tender').disabled = field('Tender').closest('label').hidden = !(partial || full);
      const total = field('InvoiceTotal').value ? scaled(field('InvoiceTotal').value,2) : amount;
      const paid = full ? total : partial ? scaled(field('PaidNow').value,2) : 0n;
      form.querySelector('.balance').textContent = total<amount ? 'Invoice total must cover this delivery.' :
        partial && (paid<=0n || paid>=total) ? 'Enter an amount below the invoice total.' :
        'Invoice · '+currency+' '+money(total)+'   /   Remaining · '+currency+' '+money(total-paid);
      form.querySelector('button').textContent = create ? 'Receive goods & create bill' : 'Receive goods & link bill';
    }
    form.addEventListener('input',refresh);
    form.addEventListener('change',refresh);
    refresh();
  }
  for (const form of document.querySelectorAll('form.settle')) {
    const input = form.elements.namedItem('Amount');
    function refresh(){
      const left=scaled(input.max,2)-scaled(input.value,2);
      form.querySelector('output').textContent=left<0n?'Amount exceeds outstanding balance.':
        'Balance after payment · '+form.dataset.currency+' '+money(left);
    }
    input.addEventListener('input',refresh);
    refresh();
  }
})();