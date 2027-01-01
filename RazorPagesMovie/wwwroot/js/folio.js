(() => {
    const root = document.querySelector('[data-folio]');
    if (!root) return;
    for (const toggle of root.querySelectorAll('[data-split]')) {
        const group=toggle.closest('form').querySelector('fieldset');
        const sync=()=>{ group.hidden=group.disabled=!toggle.checked; };
        toggle.addEventListener('change',sync);
        sync();
    }
    const { id, currency, state } = root.dataset;
    const byId = key => document.getElementById(key);
    const token = root.querySelector('[name=__RequestVerificationToken]').value;
    const endpoint = handler => {
        const url = new URL(root.dataset.page, location.href);
        url.search = new URLSearchParams({handler});
        return url;
    };
    const sections = [...root.querySelectorAll('[data-panel]')];
    const links = [...root.querySelectorAll('.fo-nav a')];
    function switchSection() {
        const target = sections.find(panel => '#' + panel.id === location.hash)
            || byId(state === '0' ? 'overview' : 'folio');
        for (const panel of sections) panel.hidden = panel !== target;
        for (const link of links) {
            if (link.hash === '#' + target.id) link.setAttribute('aria-current','page');
            else link.removeAttribute('aria-current');
        }
        if (location.hash === '#record-payment') {
            const action = root.querySelector('.pay-tools > details.pay-action');
            if (action) {
                action.open = true;
                action.querySelector('summary')?.focus();
            }
        }
        if (location.hash === '#refund-payment') byId('pay-refunds')?.showPopover?.();
        if (location.hash === '#payments') root.querySelector('.pay-more')?.focus();
        if (target.id === 'history') target.querySelector('details')?.setAttribute('open','');
        if (target.id === 'notes') loadNotes();
    }
    window.addEventListener('hashchange', switchSection);
    root.querySelectorAll('a[href^="#"]').forEach(link => link.addEventListener('click', event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey) return;
        event.preventDefault();
        history.replaceState(null,'',link.hash);
        if(link.hasAttribute('data-go-payments')) byId('pay-options')?.hidePopover?.();
        switchSection();
        if (link.hasAttribute('data-go-payments')) {
            const heading = byId('folio').querySelector('[data-payment-heading]');
            heading.focus({preventScroll:true});
            heading.scrollIntoView({block:'center'});
        } else root.scrollIntoView({block:'start'});
    }));

    async function send(handler, data) {
        data.set('__RequestVerificationToken',token);
        const finish = window.pageProgress?.begin();
        try {
            const response = await fetch(endpoint(handler), {method:'POST',body:data});
            if (!response.ok || response.redirected) throw new Error();
            return await response.json();
        } finally { finish?.(); }
    }
    const uncertain = () => Swal.fire('Status unknown','Reload and check the saved record before retrying.','warning');
    root.querySelectorAll('form[data-confirm]').forEach(form => {
        let submitting = false;
        window.addEventListener('pageshow', () => submitting = false);
        form.addEventListener('submit',async event => {
            event.preventDefault();
            event.stopImmediatePropagation();
            if (submitting) return;
            submitting = true;
            if (await keeperConfirm(form.dataset.confirm, 'Yes, proceed!')) {
                HTMLFormElement.prototype.submit.call(form);
                pageProgress.begin();
            } else submitting = false;
        },true);
        // Never allow the browser's default POST before confirmation is wired.
        const action = form.querySelector('[data-await-confirm]');
        if (action) action.disabled = false;
    });

    byId('finalizeBillBtn')?.addEventListener('click',finalizeBill);
        function finalizeBill() {
            keeperConfirm('Do you want to finalize the bill?', 'Yes, finalize it!').then(confirmed => {
                if (confirmed) {
                    const button = document.getElementById('finalizeBillBtn');
                    if (button.disabled) return;
                    const finishLoading = pageProgress.begin();
                    button.disabled = true;

                    // A failed response can follow a successful commit. Only re-read the invoice.
                    const checkStatus = (message) => Swal.fire({
                        title: 'Check invoice status',
                        text: message,
                        icon: 'warning',
                        confirmButtonText: 'Reload invoice',
                        allowOutsideClick: false,
                        allowEscapeKey: false
                    }).then(() => window.location.replace(root.dataset.page));

                    $.ajax({
                        url: root.dataset.finalize,
                        type: 'POST',
                        dataType: 'json',
                        timeout: 30000,
                        data: {
                            __RequestVerificationToken: $('input[name="__RequestVerificationToken"]').val(),
                            ReservationId: id
                        },
                        success: function (response) {
                            if (response?.success === true) {
                                Swal.fire('Finalized!', 'The bill has been finalized.', 'success')
                                    .then(() => window.location.replace(root.dataset.page));
                            } else {
                                checkStatus(response?.message || 'The server did not confirm finalization.');
                            }
                        },
                        error: function (xhr, status) {
                            const reason = {
                                400: 'The request was rejected. Refresh the page to renew the form.',
                                401: 'Your session has expired. Sign in again.',
                                403: 'Your account does not have access to finalize this invoice.',
                                200: 'The response was unexpected. You may need to sign in again.'
                            }[xhr.status] || (status === 'timeout' ? 'The request timed out.' :
                                xhr.status ? 'Server error.' : 'The connection was interrupted.');
                            const http = xhr.status ? ' (HTTP ' + xhr.status + ')' : '';
                            checkStatus(reason + http + ' Reload to check the saved status before trying again.');
                        },
                        complete: finishLoading
                    });
                }
            });
        }
    let notesRequest;
    async function loadNotes() {
        notesRequest?.abort();
        const request = notesRequest = new AbortController();
        const url = endpoint('Notes');
        url.searchParams.set('reservationId',id);
        const list = byId('notesList');
        list.setAttribute('aria-busy','true');
        list.textContent = 'Loading notes…';
        try {
            const response = await fetch(url, {signal:request.signal});
            if (!response.ok || response.redirected) throw new Error();
            const html = await response.text();
            if (request === notesRequest) list.innerHTML = html;
        } catch {
            if (request === notesRequest) list.textContent = 'Unable to load notes. Reopen Notes to retry.';
        } finally {
            if (request === notesRequest) list.removeAttribute('aria-busy');
        }
    }
    byId('addNote')?.addEventListener('click',async event => {
        const button = event.currentTarget;
        const input = byId('noteDescription');
        if (!input.value.trim()) return input.focus();
        const data = new FormData();
        data.set('reservationId',id);
        data.set('description',input.value.trim());
        button.disabled = true;
        try {
            const result = await send('AddNote',data);
            if (!result.success) return Swal.fire('Note not saved',result.message,'error');
            input.value = '';
            await loadNotes();
        } catch { uncertain(); }
        finally { button.disabled = false; }
    });

    for (const choice of document.querySelectorAll('[data-pay-choice]')) {
        const form=choice.form;
        const fields=choice.closest('[data-item-payment]').querySelector('fieldset');
        function refreshPayment(){
            fields.disabled=fields.hidden=choice.value!=='now';
            const price=Number(form.querySelector('#itemPrice,[name=amount]').value);
            const qty=Number(form.querySelector('[name="NewTransaction.ItemQty"],[name=qty]').value);
            const amount=(Math.round(price*100)*qty/100).toFixed(2);
            fields.querySelector('output').textContent=amount;
            fields.querySelector('[name="Collection.Expected"]').value=amount;
        }
        form.addEventListener('input',refreshPayment);
        form.addEventListener('change',refreshPayment);
        form.addEventListener('submit',refreshPayment,true);
        refreshPayment();
    }
    const foodForm = byId('billingForm');
    if (foodForm) {
        const category = byId('billingCategory');
        const search = byId('menuSearch');
        const price = byId('itemPrice');
        const submit = byId('submitBtn');
        const food = byId('selectedFoodId'), beverage = byId('selectedBeverageId');
        function resetItem() {
            food.value = beverage.value = price.value = '';
            submit.disabled = true;
        }
        // Search only the available menu already loaded for this property.
        const matches=byId('menuMatches');
        function filterMenu(){
            resetItem();
            price.dispatchEvent(new Event('input',{bubbles:true}));
            const term=search.value.trim().toLocaleLowerCase();
            matches.hidden=!term;
            let count=0;
            for(const button of matches.querySelectorAll('button')){
                const row=button.dataset;
                const found=row.kind===category.value && (row.name.toLocaleLowerCase().includes(term) || row.code===term);
                button.hidden=!found || ++count>20;
            }
            matches.querySelector('small').textContent=!count?'No matching items':count>20?'Showing 20 matches. Type more to narrow the list.':'';
        }
        search.addEventListener('input',filterMenu);
        category.addEventListener('change',()=>{search.value='';filterMenu();});
        search.addEventListener('keydown',event=>{
            if(!matches.hidden && (event.key==='ArrowDown'||event.key==='Enter')){
                event.preventDefault();
                matches.querySelector('button:not([hidden])')?.focus();
            }
        });
        matches.addEventListener('click',event=>{
            const button=event.target.closest('button');
            if(!button || button.hidden || matches.hidden || button.dataset.kind!==category.value) return;
            const row=button.dataset;
            resetItem();
            (row.kind==='1'?food:beverage).value=row.item;
            search.value=row.name;
            search.setCustomValidity('');
            price.value=row.price;
            price.dispatchEvent(new Event('input',{bubbles:true}));
            matches.hidden=true;
            submit.disabled=false;
            search.focus();
        });
        foodForm.addEventListener('submit',e => {
            if (!food.value && !beverage.value) {
                e.preventDefault();
                e.stopImmediatePropagation();
                search.focus();
            } else submit.disabled = true;
        },true);
    }
    byId('additionalChargesForm')?.addEventListener('submit',async event => {
        event.preventDefault();
        event.stopImmediatePropagation();
        const form = event.currentTarget;
        const button = byId('saveAdditionalCharges');
        if (button.disabled || !await keeperConfirm(form.querySelector('[data-pay-choice]')?.value==='now'?'Record this charge and payment together?':'Post this charge to the guest folio?')) return;
        button.disabled = true;
        try {
            const result = await send('AddAdditionalCharges',new FormData(form));
            if (result.success) return location.reload();
            button.disabled = false;
            keeperNotice(result.error || 'Charge not saved.');
        } catch { keeperNotice('Status unknown. Reload the folio before retrying.'); }
    },true);
    switchSection();
    // Build the attachment exclusively from the guest preview, never the staff ledger.
    function invoicePdf() {
        const doc = new window.jspdf.jsPDF();
        const navy = [21,57,76], teal = [9,105,102];
        const columns = selector => [...root.querySelector(selector).children].map(group =>
            [...group.children].map(child => child.textContent.trim()).filter(Boolean));
        const [hotel, reference] = columns('[data-invoice-head]');
        const [guest, stay] = columns('.inv-stay');
        const margin = { top:18, bottom:22, left:15, right:15 };
        doc.setDrawColor(...teal).setLineWidth(1).line(15,13,195,13);
        doc.autoTable({
            theme:'plain', margin, styles:{fontSize:9,textColor:navy,cellPadding:1.3},
            columnStyles:{0:{cellWidth:104},1:{halign:'right'}},
            body:[[ {content:hotel.shift(),styles:{font:'times',fontStyle:'bold',fontSize:19}},
                {content:reference.shift().toUpperCase(),styles:{fontSize:14,fontStyle:'bold',textColor:teal}} ],
                [hotel.join('\n'),reference.join('\n')]]
        });
        doc.autoTable({
            theme:'plain', margin, startY:doc.lastAutoTable.finalY+6,
            styles:{fillColor:[242,247,248],textColor:navy,fontSize:10,cellPadding:3,cellWidth:90},
            body:[[guest.join('\n'),stay.join('\n')]]
        });
        doc.autoTable({
            html:'[data-invoice-lines]', margin, startY:doc.lastAutoTable.finalY+7,
            showFoot:'lastPage', rowPageBreak:'avoid', theme:'striped',
            styles:{fontSize:9,cellPadding:3,textColor:navy},
            headStyles:{fillColor:teal,textColor:255},footStyles:{fillColor:navy,textColor:255,fontSize:11},
            didParseCell({cell,column}) {
                if (column.index > 0) cell.styles.halign='right';
            }
        });
        const payments = root.querySelector('#invoice [data-payment-lines]');
        if (payments) doc.autoTable({
            html:payments, margin, startY:doc.lastAutoTable.finalY+5,
            showFoot:'lastPage', rowPageBreak:'avoid', theme:'striped',
            styles:{fontSize:9,cellPadding:3,textColor:navy},
            headStyles:{fillColor:teal},footStyles:{fillColor:navy},
            columnStyles:{3:{halign:'right'}}
        });
        const terms = [...root.querySelector('[data-invoice-terms]').children].map(el => [el.textContent.trim()]);
        doc.autoTable({body:terms,theme:'plain',margin,pageBreak:'avoid',
            startY:doc.lastAutoTable.finalY+7,styles:{fontSize:8,textColor:navy,cellPadding:1},
            didParseCell({row,cell}) { if (!row.index) cell.styles.fontStyle='bold'; }});
        const pages = doc.getNumberOfPages();
        for (let page=1; page<=pages; page++) {
            doc.setPage(page);
            doc.setFont('helvetica','normal').setTextColor(...teal).setFontSize(9);
            doc.text(root.querySelector('.inv-thanks').textContent.trim(),15,286);
            doc.text(reference[0]+'   /   '+page+' of '+pages,195,286,{align:'right'});
        }
        return doc.output('blob');
    }
    byId('printInvoice')?.addEventListener('click',() => window.print());
    byId('sendBillButton')?.addEventListener('click',async event => {
        const button = event.currentTarget;
        if (!await keeperConfirm('Email this invoice to the lead guest?')) return;
        button.disabled = true;
        try {
            const data = new FormData();
            data.set('reservationId', id);
            data.set('pdf', invoicePdf(), 'Bill.pdf');
            const result = await send('SendEmailWithPDF',data);
            await Swal.fire({ title: result.success ? 'Invoice sent' : 'Delivery failed',
                text: result.message, icon: result.success ? 'success' : 'error' });
        } catch { uncertain(); }
        finally { button.disabled = false; }
    });
})();