(() => {
    const form = document.querySelector('[data-cash-controls]');
    if (!form) return;
    const action = form.querySelector('#Entry_Kind');
    const fields = {
        Amount: 'Float Count Expense Apply Transfer Opening CarryForward MoveDeposit Complimentary ServiceCharge Reconcile RefundDeposit InvoiceAR',
        StayId: 'Apply Transfer MoveDeposit Complimentary ServiceCharge RefundDeposit InvoiceAR Reverse',
        Tender: 'Reconcile RefundDeposit',
        Window: 'Apply Transfer Complimentary InvoiceAR',
        Destination: 'Transfer',
        Original: 'Reverse ApproveVariance',
        ReplacementStayId: 'MoveDeposit',
        Debtor: 'InvoiceAR',
        Due: 'InvoiceAR',
        Rate: 'Rate'
    };
    function refresh() {
        for (const [name, kinds] of Object.entries(fields)) {
            const input = form.querySelector('#Entry_' + name);
            if (!input) continue;
            input.disabled = !kinds.split(' ').includes(action.value);
            input.closest('label').hidden = input.disabled;
        }
    }
    action.addEventListener('change',refresh);
    refresh();
})();
