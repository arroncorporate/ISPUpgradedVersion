// (function(){
// 'use strict'; const $=id=>document.getElementById(id); const params=new URLSearchParams(location.search);
// const quoteId=Number(params.get('quoteId')||0), quotationId=Number(params.get('quotationId')||0), productId=Number(params.get('productId')||0);
// const base='/EngineeringAboveGenerateSlip/'; let slip=null, recipientTimer=null;
// const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
// const money=v=>Number(v||0).toLocaleString('en-IN',{minimumFractionDigits:2,maximumFractionDigits:2});
// function showError(msg){$('errorBox').textContent=msg;$('errorBox').style.display='block';window.scrollTo({top:0,behavior:'smooth'});}
// function hideError(){$('errorBox').style.display='none';}
// function section(id,has){$(id).style.display=has?'':'none';}
// window.toggleSection=function(id){const s=$(id);if(!s)return;const content=s.querySelector('.content'),arrow=s.querySelector('.section-arrow');const hide=getComputedStyle(content).display!=='none';content.style.display=hide?'none':'block';s.classList.toggle('collapsed',hide);s.classList.toggle('expanded',!hide);if(arrow)arrow.innerHTML=hide?'⌄':'⌃';};
// function fillRows(id,items,left,right){$(id).innerHTML=(items||[]).map(x=>`<tr><td>${esc(x[left]||'')}</td><td>${esc(x[right]||'')}</td></tr>`).join('');}
// function fillList(id,items){$(id).innerHTML=(items||[]).map(x=>`<li>${esc(x)}</li>`).join('');}
// function pick(obj,...keys){for(const key of keys){const value=obj&&obj[key];if(value!==undefined&&value!==null&&String(value).trim()!=='')return String(value);}return '';}
// function render(m){slip=m; const uniqueNumber=pick(m,'UniqueNumber','uniqueNumber','unique_Number'); if($('uniqueNumber')) $('uniqueNumber').textContent=uniqueNumber||'';
// $('insuredName').textContent=m.insuredName||'';$('address').innerHTML=esc(m.address||'').replace(/\r?\n/g,'<br>');$('policyPeriod').textContent=m.policyPeriod||'';$('projectPeriod').textContent=m.projectPeriod||'';$('projectDescription').textContent=m.projectDescription||'';$('projectCost').textContent=money(m.projectCost);$('occupancy').innerHTML=esc(m.occupancy||'').replace(/\r?\n/g,'<br>');if($('notesText')) $('notesText').textContent=pick(m,'Notes','notes');section('notesSection',!!pick(m,'Notes','notes').trim());
// const loc=m.locations||[]; $('locationsBody').innerHTML=loc.map(x=>`<tr><td>${x.locationNo||''}</td><td class="left">${esc(x.companyName)}</td><td class="left">${esc(x.occupancy)}</td><td>${esc(x.stateName)}</td><td>${esc(x.eqZone)}</td><td>${money(x.totalSI)}</td><td>${money(x.basicPremium)}</td><td>${money(x.stfiAmt)}</td><td>${money(x.eqAmt)}</td><td>${money(x.terrorismAmt)}</td><td>${money(x.totalPremium)}</td><td>${money(x.gstAmt)}</td><td>${money(x.finalPremium)}</td></tr>`).join('');
// const sums={totalSI:m.totalSI,totalBasicPremium:m.totalBasicPremium,totalSTFI:m.totalSTFI,totalEQ:m.totalEQ,totalTerrorism:m.totalTerrorism,totalPremiumBeforeGST:m.totalPremiumBeforeGST,totalGST:m.totalGST,grandTotal:m.grandTotal}; $('totalSI').textContent=money(sums.totalSI);$('totalBasic').textContent=money(sums.totalBasicPremium);$('totalStfi').textContent=money(sums.totalSTFI);$('totalEq').textContent=money(sums.totalEQ);$('totalTerrorism').textContent=money(sums.totalTerrorism);$('totalBeforeGst').textContent=money(sums.totalPremiumBeforeGST);$('totalGst').textContent=money(sums.totalGST);$('grandTotal').textContent=money(sums.grandTotal);
// $('summaryCards').innerHTML=[['Basic Premium',sums.totalBasicPremium],['STFI',sums.totalSTFI],['Earthquake',sums.totalEQ],['NatCat Total',m.totalNatCat],['Terrorism',sums.totalTerrorism],['Premium Before GST',sums.totalPremiumBeforeGST],['GST',sums.totalGST],['Grand Total',sums.grandTotal]].map((x,i)=>`<div class="summary-card ${i===7?'grand-total':''}"><div class="label">${x[0]}</div><div class="value">₹ ${money(x[1])}</div></div>`).join('');section('annexSection',loc.length>0);
// $('projects').innerHTML=(m.projects||[]).map(p=>`<div class="claim-card"><div class="claim-card-title">${esc(p.projectName)}</div><table class="claim-table"><thead><tr><th>Sr. No.</th><th>Details</th><th>Inputs (in Cr.)</th></tr></thead><tbody>${(p.rows||[]).map(r=>`<tr class="${r.isTotal?'claim-total':''}"><td>${esc(r.srNo)}</td><td class="left">${esc(r.heading)}${r.remarks?'<br>'+esc(r.remarks):''}</td><td>${money(r.amount)}</td></tr>`).join('')}</tbody></table></div>`).join('');section('projectSection',(m.projects||[]).length>0);
// fillRows('addons',m.addons,'name','value');section('addonSection',(m.addons||[]).length>0);fillRows('clauses',m.clauses,'name','value');section('clauseSection',(m.clauses||[]).length>0);fillRows('deductibles',(m.deductibles||[]).map(x=>({...x,value:pick(x,'value','Value')||'As Per Tariff'})),'description','value');section('deductibleSection',(m.deductibles||[]).length>0);fillList('specialConditions',m.specialConditions);section('specialSection',(m.specialConditions||[]).length>0);fillList('exclusions',m.exclusions);section('exclusionSection',(m.exclusions||[]).length>0);
// $('mailSubject').value='Engineering / Erection All Risk (EAR) - Quotation';$('mailBody').value='Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n- Deductibles\n- Key terms, conditions, warranties, and exclusions\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.';
// }
// async function load(){if(quoteId<=0||quotationId<=0){showError('Quote ID and Quotation ID are required. Open this page from a saved quotation.');return;}try{const r=await fetch(base+'Data?'+new URLSearchParams({quoteId,quotationId,productId}),{credentials:'same-origin'});if(!r.ok)throw new Error(await r.text()||'Unable to load quotation.');const m=await r.json();render(m);if(params.get('mailsent')==='true'){alert('Quotation has been sent to '+(params.get('to')||'recipient'));history.replaceState(null,'',location.pathname+'?'+new URLSearchParams({quoteId,quotationId,productId}));}if(params.get('print')==='true'){document.querySelectorAll('.section').forEach(s=>{s.classList.remove('collapsed');s.querySelector('.content').style.display='block';});setTimeout(()=>window.print(),250);}}catch(e){showError(e.message||'Error loading quotation data.');}}
// function exportFile(action){if(!quoteId||!quotationId){showError('Quote ID and Quotation ID are required.');return;}location.href=base+action+'?'+new URLSearchParams({quoteId,quotationId,productId});}
// $('excelBtn').onclick=()=>exportFile('ExportExcel');$('wordBtn').onclick=()=>exportFile('ExportWord');$('pdfBtn').onclick=()=>exportFile('ExportPdf');$('printBtn').onclick=()=>{document.querySelectorAll('.section').forEach(s=>{s.classList.remove('collapsed');s.querySelector('.content').style.display='block';});window.print();};$('logoutBtn').onclick=()=>{sessionStorage.clear();location.href='/AdminLogin.html';};
// function setMailError(message){const el=$('mailError');el.textContent=message||'';el.hidden=!message;}
// function openMail(){setMailError('');$('mailOverlay').hidden=false;$('mailPopup').hidden=false;$('mailOverlay').setAttribute('aria-hidden','false');$('mailPopup').setAttribute('aria-hidden','false');$('mailTo').focus();}
// function closeMail(){$('mailOverlay').hidden=true;$('mailPopup').hidden=true;$('mailOverlay').setAttribute('aria-hidden','true');$('mailPopup').setAttribute('aria-hidden','true');document.querySelectorAll('.mail-suggestions').forEach(x=>{x.hidden=true;x.replaceChildren();});}
// $('mailBtn').onclick=openMail;$('closeMail').onclick=closeMail;$('cancelMail').onclick=closeMail;$('mailOverlay').onclick=closeMail;
// document.addEventListener('keydown',e=>{if(e.key==='Escape'&&!$('mailPopup').hidden)closeMail();});
// const recipientCache=new Map(), recipientRequests=new Map();
// function pick(obj,...keys){for(const k of keys){if(obj&&obj[k]!=null&&String(obj[k]).trim()!=='')return String(obj[k]);}return '';}
// function appendRecipients(input,addresses){const pieces=input.value.split(/[;,]/);pieces.pop();const existing=pieces.map(x=>x.trim()).filter(Boolean);const unique=new Map();[...existing,...addresses].forEach(address=>{const v=String(address||'').trim();if(v)unique.set(v.toLowerCase(),v);});input.value=unique.size?[...unique.values()].join('; ')+'; ':'';const box=$(input.id==='mailTo'?'acListTo':'acListCC');if(box){box.hidden=true;box.replaceChildren();}input.focus();}
// function renderRecipients(input,rows){const box=$(input.id==='mailTo'?'acListTo':'acListCC');if(!box)return;box.replaceChildren();
//  const normalized=(rows||[]).map(x=>({email:pick(x,'emailAddress','EmailAddress','email','Email').trim(),group:pick(x,'groupName','GroupName','group','Group').trim(),name:pick(x,'displayName','DisplayName','name','Name').trim()})).filter(x=>x.email);
//  const groups=new Map();normalized.forEach(x=>{if(!x.group)return;const key=x.group.toLowerCase();if(!groups.has(key))groups.set(key,{name:x.group,emails:new Map()});groups.get(key).emails.set(x.email.toLowerCase(),x.email);});
//  function addOption(title,detail,emails,isGroup){const button=document.createElement('button');button.type='button';button.className='mail-suggestion'+(isGroup?' mail-group-suggestion':'');button.setAttribute('role','option');const strong=document.createElement('strong');strong.textContent=title;button.appendChild(strong);const small=document.createElement('small');small.textContent=detail;button.appendChild(small);button.addEventListener('click',()=>appendRecipients(input,emails));box.appendChild(button);}
//  groups.forEach(g=>addOption('Group: '+g.name,g.emails.size+' email recipient(s) — select to add all',[...g.emails.values()],true));
//  const unique=new Map();normalized.forEach(x=>{if(!unique.has(x.email.toLowerCase()))unique.set(x.email.toLowerCase(),x);});
//  unique.forEach(x=>addOption(x.name?x.name+' <'+x.email+'>':x.email,x.group||'Email recipient',[x.email],false));
//  box.hidden=box.childElementCount===0;
// }
// async function searchRecipients(input){const box=$(input.id==='mailTo'?'acListTo':'acListCC');if(!box)return;const term=input.value.split(/[;,]/).pop().trim();if(term.length<2){box.replaceChildren();box.hidden=true;return;}const key=term.toLowerCase();if(recipientCache.has(key)){renderRecipients(input,recipientCache.get(key));return;}
//  const previous=recipientRequests.get(input.id);if(previous)previous.abort();const controller=new AbortController();recipientRequests.set(input.id,controller);
//  try{const r=await fetch(base+'email-recipients?'+new URLSearchParams({searchTerm:term}),{credentials:'same-origin',cache:'no-store',signal:controller.signal});if(!r.ok)throw new Error('Recipient search failed.');const data=await r.json();if(input.value.split(/[;,]/).pop().trim().toLowerCase()!==key)return;const rows=Array.isArray(data)?data:[];recipientCache.set(key,rows);if(recipientCache.size>50)recipientCache.delete(recipientCache.keys().next().value);renderRecipients(input,rows);}catch(err){if(err.name!=='AbortError'){box.replaceChildren();const item=document.createElement('div');item.className='mail-suggestion';item.textContent='Unable to search email recipients. You can still type an email address manually.';box.appendChild(item);box.hidden=false;}}
// }
// [['mailTo','acListTo'],['mailCc','acListCC']].forEach(([inputId])=>$(inputId).addEventListener('input',()=>{clearTimeout(recipientTimer);recipientTimer=setTimeout(()=>searchRecipients($(inputId)),250);}));
// document.addEventListener('click',e=>{if(!e.target.closest('.mail-recipient-wrap'))document.querySelectorAll('.mail-suggestions').forEach(x=>x.hidden=true);});
// document.querySelectorAll('[data-remove]').forEach(b=>b.onclick=()=>$(b.dataset.remove).checked=false);


//     async function getOutlookMsal() {
//         if (!window.msal) {
//             throw new Error('MSAL Browser library is not loaded.');
//         }

//         if (window.msalReady) {
//             await window.msalReady;
//         }

//         const msal = window.msalInstance;

//         if (!msal || typeof msal.getAllAccounts !== 'function') {
//             throw new Error(
//                 'MSAL is not initialized. Check /js/msal-config.js.'
//             );
//         }

//         let account = msal.getActiveAccount() || msal.getAllAccounts()[0];

//         if (!account) {
//             const result = await msal.loginPopup({
//                 scopes: ['User.Read', 'Mail.ReadWrite']
//             });

//             account = result.account;

//             if (account) {
//                 msal.setActiveAccount(account);
//             }
//         }

//         if (!account) {
//             throw new Error('Microsoft 365 sign-in was not completed.');
//         }

//         let tokenResult;

//         try {
//             tokenResult = await msal.acquireTokenSilent({
//                 account,
//                 scopes: ['User.Read', 'Mail.ReadWrite']
//             });
//         } catch {
//             tokenResult = await msal.acquireTokenPopup({
//                 account,
//                 scopes: ['User.Read', 'Mail.ReadWrite']
//             });
//         }

//         if (!tokenResult?.accessToken) {
//             throw new Error('Unable to obtain Microsoft Graph access token.');
//         }

//         return tokenResult.accessToken;
//     }

//     async function getEngineeringAttachment(action) {
//         const url = base + action + '?' + new URLSearchParams({
//             quoteId,
//             quotationId,
//             productId
//         });

//         const response = await fetch(url, {
//             credentials: 'same-origin'
//         });

//         if (!response.ok) {
//             throw new Error(
//                 `${action} failed (${response.status}).`
//             );
//         }

//         const blob = await response.blob();

//         if (!blob.size) {
//             throw new Error(`${action} returned an empty file.`);
//         }

//         const disposition =
//             response.headers.get('Content-Disposition') || '';

//         const encodedName =
//             /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];

//         const plainName =
//             /filename="?([^";]+)"?/i.exec(disposition)?.[1];

//         let fileName = plainName;

//         if (encodedName) {
//             try {
//                 fileName = decodeURIComponent(encodedName);
//             } catch {
//                 fileName = plainName;
//             }
//         }

//         const isExcel = action === 'ExportExcel';

//         return {
//             name: fileName ||
//                 `Engineering_Above_Risk_${quotationId}.${isExcel ? 'xlsx' : 'pdf'}`,
//             contentType: isExcel
//                 ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
//                 : 'application/pdf',
//             blob
//         };
//     }
//     $('mailForm').addEventListener('submit', async e => {
//         e.preventDefault(); setMailError(''); const to = $('mailTo').value.trim(), cc = $('mailCc').value.trim(), subject = $('mailSubject').value.trim(); const emailRe = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/; const valid = v => !v || v.split(/[;,]/).map(x => x.trim()).filter(Boolean).every(x => emailRe.test(x)); if (!to || !valid(to)) { setMailError('Please enter a valid To email address or select a recipient group.'); $('mailTo').focus(); return; } if (!valid(cc)) { setMailError('Please enter valid CC email address(es).'); $('mailCc').focus(); return; } if (!subject) { setMailError('Please enter the email subject.'); $('mailSubject').focus(); return; } if (!quoteId || !quotationId) { setMailError('Quote ID and Quotation ID are required. Reopen Generate Slip from the saved quotation.'); return; }
//  const btn=$('sendMailBtn');btn.disabled=true;btn.textContent='Sending…';try{const r=await fetch(base+'SendMail',{method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json','Accept':'application/json'},body:JSON.stringify({quoteId,quotationId,productId,to:to.replace(/[;,]\s*/g,';'),cc:cc.replace(/[;,]\s*/g,';'),subject,body:$('mailBody').value,keepExcel:$('keepExcel').checked?'1':'0',keepPdf:$('keepPdf').checked?'1':'0'})});const data=await r.json().catch(()=>({message:'Unexpected server response.'}));if(!r.ok||!data.success)throw new Error(data.message||'Unable to send email.');closeMail();alert('Quotation has been sent to '+to);}catch(err){setMailError(err.message||'Failed to send mail.');}finally{btn.disabled=false;btn.textContent='Send Mail';}});
// $('backBtnLink').href='/Engineering/premium-calc.html?'+new URLSearchParams({productId,quotationId,quoteId,Info:productId,QuotationID:quotationId,QuoteID:quoteId});

// load();
// })();
/// bewlo new

// (function () {
//     'use strict'; const $ = id => document.getElementById(id); const params = new URLSearchParams(location.search);
//     const quoteId = Number(params.get('quoteId') || 0), quotationId = Number(params.get('quotationId') || 0), productId = Number(params.get('productId') || 0);
//     const base = '/EngineeringAboveGenerateSlip/'; let slip = null, recipientTimer = null;
//     const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
//     const money = v => Number(v || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
//     function showError(msg) { $('errorBox').textContent = msg; $('errorBox').style.display = 'block'; window.scrollTo({ top: 0, behavior: 'smooth' }); }
//     function hideError() { $('errorBox').style.display = 'none'; }
//     function section(id, has) { $(id).style.display = has ? '' : 'none'; }
//     window.toggleSection = function (id) { const s = $(id); if (!s) return; const content = s.querySelector('.content'), arrow = s.querySelector('.section-arrow'); const hide = getComputedStyle(content).display !== 'none'; content.style.display = hide ? 'none' : 'block'; s.classList.toggle('collapsed', hide); s.classList.toggle('expanded', !hide); if (arrow) arrow.innerHTML = hide ? '⌄' : '⌃'; };
//     function fillRows(id, items, left, right) { $(id).innerHTML = (items || []).map(x => `<tr><td>${esc(x[left] || '')}</td><td>${esc(x[right] || '')}</td></tr>`).join(''); }
//     function fillList(id, items) { $(id).innerHTML = (items || []).map(x => `<li>${esc(x)}</li>`).join(''); }
//     function pick(obj, ...keys) { for (const key of keys) { const value = obj && obj[key]; if (value !== undefined && value !== null && String(value).trim() !== '') return String(value); } return ''; }
//     function render(m) {
//         slip = m; const uniqueNumber = pick(m, 'UniqueNumber', 'uniqueNumber', 'unique_Number'); if ($('uniqueNumber')) $('uniqueNumber').textContent = uniqueNumber || '';
//         $('insuredName').textContent = m.insuredName || ''; $('address').innerHTML = esc(m.address || '').replace(/\r?\n/g, '<br>'); $('policyPeriod').textContent = m.policyPeriod || ''; $('projectPeriod').textContent = m.projectPeriod || ''; $('projectDescription').textContent = m.projectDescription || ''; $('projectCost').textContent = money(m.projectCost); $('occupancy').innerHTML = esc(m.occupancy || '').replace(/\r?\n/g, '<br>'); if ($('notesText')) $('notesText').textContent = pick(m, 'Notes', 'notes'); section('notesSection', !!pick(m, 'Notes', 'notes').trim());
//         const loc = m.locations || []; $('locationsBody').innerHTML = loc.map(x => `<tr><td>${x.locationNo || ''}</td><td class="left">${esc(x.companyName)}</td><td class="left">${esc(x.occupancy)}</td><td>${esc(x.stateName)}</td><td>${esc(x.eqZone)}</td><td>${money(x.totalSI)}</td><td>${money(x.basicPremium)}</td><td>${money(x.stfiAmt)}</td><td>${money(x.eqAmt)}</td><td>${money(x.terrorismAmt)}</td><td>${money(x.totalPremium)}</td><td>${money(x.gstAmt)}</td><td>${money(x.finalPremium)}</td></tr>`).join('');
//         const sums = { totalSI: m.totalSI, totalBasicPremium: m.totalBasicPremium, totalSTFI: m.totalSTFI, totalEQ: m.totalEQ, totalTerrorism: m.totalTerrorism, totalPremiumBeforeGST: m.totalPremiumBeforeGST, totalGST: m.totalGST, grandTotal: m.grandTotal }; $('totalSI').textContent = money(sums.totalSI); $('totalBasic').textContent = money(sums.totalBasicPremium); $('totalStfi').textContent = money(sums.totalSTFI); $('totalEq').textContent = money(sums.totalEQ); $('totalTerrorism').textContent = money(sums.totalTerrorism); $('totalBeforeGst').textContent = money(sums.totalPremiumBeforeGST); $('totalGst').textContent = money(sums.totalGST); $('grandTotal').textContent = money(sums.grandTotal);
//         $('summaryCards').innerHTML = [['Basic Premium', sums.totalBasicPremium], ['STFI', sums.totalSTFI], ['Earthquake', sums.totalEQ], ['NatCat Total', m.totalNatCat], ['Terrorism', sums.totalTerrorism], ['Premium Before GST', sums.totalPremiumBeforeGST], ['GST', sums.totalGST], ['Grand Total', sums.grandTotal]].map((x, i) => `<div class="summary-card ${i === 7 ? 'grand-total' : ''}"><div class="label">${x[0]}</div><div class="value">₹ ${money(x[1])}</div></div>`).join(''); section('annexSection', loc.length > 0);
//         $('projects').innerHTML = (m.projects || []).map(p => `<div class="claim-card"><div class="claim-card-title">${esc(p.projectName)}</div><table class="claim-table"><thead><tr><th>Sr. No.</th><th>Details</th><th>Inputs (in Cr.)</th></tr></thead><tbody>${(p.rows || []).map(r => `<tr class="${r.isTotal ? 'claim-total' : ''}"><td>${esc(r.srNo)}</td><td class="left">${esc(r.heading)}${r.remarks ? '<br>' + esc(r.remarks) : ''}</td><td>${money(r.amount)}</td></tr>`).join('')}</tbody></table></div>`).join(''); section('projectSection', (m.projects || []).length > 0);
//         fillRows('addons', m.addons, 'name', 'value'); section('addonSection', (m.addons || []).length > 0); fillRows('clauses', m.clauses, 'name', 'value'); section('clauseSection', (m.clauses || []).length > 0); fillRows('deductibles', (m.deductibles || []).map(x => ({ ...x, value: pick(x, 'value', 'Value') || 'As Per Tariff' })), 'description', 'value'); section('deductibleSection', (m.deductibles || []).length > 0); fillList('specialConditions', m.specialConditions); section('specialSection', (m.specialConditions || []).length > 0); fillList('exclusions', m.exclusions); section('exclusionSection', (m.exclusions || []).length > 0);
//         $('mailSubject').value = 'Engineering / Erection All Risk (EAR) - Quotation'; $('mailBody').value = 'Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n- Deductibles\n- Key terms, conditions, warranties, and exclusions\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.';
//     }
//     async function load() { if (quoteId <= 0 || quotationId <= 0) { showError('Quote ID and Quotation ID are required. Open this page from a saved quotation.'); return; } try { const r = await fetch(base + 'Data?' + new URLSearchParams({ quoteId, quotationId, productId }), { credentials: 'same-origin' }); if (!r.ok) throw new Error(await r.text() || 'Unable to load quotation.'); const m = await r.json(); render(m); if (params.get('mailsent') === 'true') { alert('Quotation has been sent to ' + (params.get('to') || 'recipient')); history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({ quoteId, quotationId, productId })); } if (params.get('print') === 'true') { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); setTimeout(() => window.print(), 250); } } catch (e) { showError(e.message || 'Error loading quotation data.'); } }
//     function exportFile(action) { if (!quoteId || !quotationId) { showError('Quote ID and Quotation ID are required.'); return; } location.href = base + action + '?' + new URLSearchParams({ quoteId, quotationId, productId }); }
//     $('excelBtn').onclick = () => exportFile('ExportExcel'); $('wordBtn').onclick = () => exportFile('ExportWord'); $('pdfBtn').onclick = () => exportFile('ExportPdf'); $('printBtn').onclick = () => { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); window.print(); }; $('logoutBtn').onclick = () => { sessionStorage.clear(); location.href = '/AdminLogin.html'; };
//     function setMailError(message) { const el = $('mailError'); el.textContent = message || ''; el.hidden = !message; }
//     function openMail() { setMailError(''); $('mailOverlay').hidden = false; $('mailPopup').hidden = false; $('mailOverlay').setAttribute('aria-hidden', 'false'); $('mailPopup').setAttribute('aria-hidden', 'false'); $('mailTo').focus(); }
//     function closeMail() { $('mailOverlay').hidden = true; $('mailPopup').hidden = true; $('mailOverlay').setAttribute('aria-hidden', 'true'); $('mailPopup').setAttribute('aria-hidden', 'true'); document.querySelectorAll('.mail-suggestions').forEach(x => { x.hidden = true; x.replaceChildren(); }); }
//     $('mailBtn').onclick = openMail; $('closeMail').onclick = closeMail; $('cancelMail').onclick = closeMail; $('mailOverlay').onclick = closeMail;
//     document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMail(); });
//     const recipientCache = new Map(), recipientRequests = new Map();
//     function pick(obj, ...keys) { for (const k of keys) { if (obj && obj[k] != null && String(obj[k]).trim() !== '') return String(obj[k]); } return ''; }
//     function appendRecipients(input, addresses) { const pieces = input.value.split(/[;,]/); pieces.pop(); const existing = pieces.map(x => x.trim()).filter(Boolean); const unique = new Map();[...existing, ...addresses].forEach(address => { const v = String(address || '').trim(); if (v) unique.set(v.toLowerCase(), v); }); input.value = unique.size ? [...unique.values()].join('; ') + '; ' : ''; const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (box) { box.hidden = true; box.replaceChildren(); } input.focus(); }
//     function renderRecipients(input, rows) {
//         const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; box.replaceChildren();
//         const normalized = (rows || []).map(x => ({ email: pick(x, 'emailAddress', 'EmailAddress', 'email', 'Email').trim(), group: pick(x, 'groupName', 'GroupName', 'group', 'Group').trim(), name: pick(x, 'displayName', 'DisplayName', 'name', 'Name').trim() })).filter(x => x.email);
//         const groups = new Map(); normalized.forEach(x => { if (!x.group) return; const key = x.group.toLowerCase(); if (!groups.has(key)) groups.set(key, { name: x.group, emails: new Map() }); groups.get(key).emails.set(x.email.toLowerCase(), x.email); });
//         function addOption(title, detail, emails, isGroup) { const button = document.createElement('button'); button.type = 'button'; button.className = 'mail-suggestion' + (isGroup ? ' mail-group-suggestion' : ''); button.setAttribute('role', 'option'); const strong = document.createElement('strong'); strong.textContent = title; button.appendChild(strong); const small = document.createElement('small'); small.textContent = detail; button.appendChild(small); button.addEventListener('click', () => appendRecipients(input, emails)); box.appendChild(button); }
//         groups.forEach(g => addOption('Group: ' + g.name, g.emails.size + ' email recipient(s) — select to add all', [...g.emails.values()], true));
//         const unique = new Map(); normalized.forEach(x => { if (!unique.has(x.email.toLowerCase())) unique.set(x.email.toLowerCase(), x); });
//         unique.forEach(x => addOption(x.name ? x.name + ' <' + x.email + '>' : x.email, x.group || 'Email recipient', [x.email], false));
//         box.hidden = box.childElementCount === 0;
//     }
//     async function searchRecipients(input) {
//         const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; const term = input.value.split(/[;,]/).pop().trim(); if (term.length < 2) { box.replaceChildren(); box.hidden = true; return; } const key = term.toLowerCase(); if (recipientCache.has(key)) { renderRecipients(input, recipientCache.get(key)); return; }
//         const previous = recipientRequests.get(input.id); if (previous) previous.abort(); const controller = new AbortController(); recipientRequests.set(input.id, controller);
//         try { const r = await fetch(base + 'email-recipients?' + new URLSearchParams({ searchTerm: term }), { credentials: 'same-origin', cache: 'no-store', signal: controller.signal }); if (!r.ok) throw new Error('Recipient search failed.'); const data = await r.json(); if (input.value.split(/[;,]/).pop().trim().toLowerCase() !== key) return; const rows = Array.isArray(data) ? data : []; recipientCache.set(key, rows); if (recipientCache.size > 50) recipientCache.delete(recipientCache.keys().next().value); renderRecipients(input, rows); } catch (err) { if (err.name !== 'AbortError') { box.replaceChildren(); const item = document.createElement('div'); item.className = 'mail-suggestion'; item.textContent = 'Unable to search email recipients. You can still type an email address manually.'; box.appendChild(item); box.hidden = false; } }
//     }
//     [['mailTo', 'acListTo'], ['mailCc', 'acListCC']].forEach(([inputId]) => $(inputId).addEventListener('input', () => { clearTimeout(recipientTimer); recipientTimer = setTimeout(() => searchRecipients($(inputId)), 250); }));
//     document.addEventListener('click', e => { if (!e.target.closest('.mail-recipient-wrap')) document.querySelectorAll('.mail-suggestions').forEach(x => x.hidden = true); });
//     document.querySelectorAll('[data-remove]').forEach(b => b.onclick = () => $(b.dataset.remove).checked = false);


//     async function getOutlookMsal() {
//         function loadScriptOnce(src) {
//             return new Promise((resolve, reject) => {
//                 const existing = [...document.scripts].find(script => script.src === new URL(src, location.href).href);
//                 if (existing) {
//                     if (existing.dataset.loaded === 'true') return resolve();
//                     existing.addEventListener('load', resolve, { once: true });
//                     existing.addEventListener('error', () => reject(new Error('Could not load script: ' + src)), { once: true });
//                     return;
//                 }

//                 const script = document.createElement('script');
//                 script.src = src;
//                 script.async = true;
//                 script.onload = () => {
//                     script.dataset.loaded = 'true';
//                     resolve();
//                 };
//                 script.onerror = () => reject(new Error('Could not load script: ' + src));
//                 document.head.appendChild(script);
//             });
//         }

//         if (!window.msal) {
//             await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
//         }
//         if (!window.msal) {
//             throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');
//         }

//         if (!window.msalReady && !window.msalInstance) {
//             await loadScriptOnce('/js/msal-config.js?v=20261015-1');
//         }
//         if (window.msalReady) {
//             await window.msalReady;
//         }

//         const msal = window.msalInstance;
//         if (!msal || typeof msal.getAllAccounts !== 'function') {
//             throw new Error('MSAL is not initialized. Check /js/msal-config.js and its Azure Entra configuration.');
//         }

//         let account = msal.getActiveAccount() || msal.getAllAccounts()[0];
//         if (!account) {
//             const result = await msal.loginPopup({ scopes: ['User.Read', 'Mail.ReadWrite'] });
//             account = result.account;
//             if (account) msal.setActiveAccount(account);
//         }
//         if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

//         let tokenResult;
//         try {
//             tokenResult = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.ReadWrite'] });
//         } catch {
//             tokenResult = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.ReadWrite'] });
//         }
//         if (!tokenResult?.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
//         return tokenResult.accessToken;
//     }

//     async function getEngineeringAttachment(action) {
//         const url = base + action + '?' + new URLSearchParams({
//             quoteId,
//             quotationId,
//             productId
//         });

//         const response = await fetch(url, {
//             credentials: 'same-origin'
//         });

//         if (!response.ok) {
//             throw new Error(
//                 `${action} failed (${response.status}).`
//             );
//         }

//         const blob = await response.blob();

//         if (!blob.size) {
//             throw new Error(`${action} returned an empty file.`);
//         }

//         const disposition =
//             response.headers.get('Content-Disposition') || '';

//         const encodedName =
//             /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];

//         const plainName =
//             /filename="?([^";]+)"?/i.exec(disposition)?.[1];

//         let fileName = plainName;

//         if (encodedName) {
//             try {
//                 fileName = decodeURIComponent(encodedName);
//             } catch {
//                 fileName = plainName;
//             }
//         }

//         const isExcel = action === 'ExportExcel';

//         return {
//             name: fileName ||
//                 `Engineering_Above_Risk_${quotationId}.${isExcel ? 'xlsx' : 'pdf'}`,
//             contentType: isExcel
//                 ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
//                 : 'application/pdf',
//             blob
//         };
//     }

//     function engineeringBlobToBase64(blob) {
//         return new Promise((resolve, reject) => {
//             const reader = new FileReader();

//             reader.onload = () => {
//                 const result = reader.result;
//                 resolve(result.substring(result.indexOf(',') + 1));
//             };

//             reader.onerror = () => {
//                 reject(new Error('Unable to read attachment.'));
//             };

//             reader.readAsDataURL(blob);
//         });
//     }

//     $('mailForm').addEventListener('submit', async e => {
//         e.preventDefault();
//         setMailError('');

//         const to = $('mailTo').value.trim();
//         const cc = $('mailCc').value.trim();
//         const subject = $('mailSubject').value.trim();
//         const body = $('mailBody').value;
//         const emailRe = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
//         const normalizeEmails = value =>
//             value.split(/[;,]/).map(x => x.trim()).filter(Boolean);
//         const toEmails = normalizeEmails(to);
//         const ccEmails = normalizeEmails(cc);

//         if (!toEmails.length || !toEmails.every(email => emailRe.test(email))) {
//             setMailError('Please enter a valid To email address or select a recipient group.');
//             $('mailTo').focus();
//             return;
//         }

//         if (!ccEmails.every(email => emailRe.test(email))) {
//             setMailError('Please enter valid CC email address(es).');
//             $('mailCc').focus();
//             return;
//         }

//         const toSet = new Set(toEmails.map(email => email.toLowerCase()));
//         const duplicateCc = [...new Set(
//             ccEmails.filter(email => toSet.has(email.toLowerCase()))
//         )];

//         if (duplicateCc.length) {
//             setMailError(`${duplicateCc.join(', ')} ${duplicateCc.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`);
//             $('mailCc').focus();
//             return;
//         }

//         if (!subject) {
//             setMailError('Please enter the email subject.');
//             $('mailSubject').focus();
//             return;
//         }

//         if (!quoteId || !quotationId) {
//             setMailError('Quote ID and Quotation ID are required. Reopen Generate Slip from the saved quotation.');
//             return;
//         }

//         const keepExcel = $('keepExcel').checked;
//         const keepPdf = $('keepPdf').checked;
//         if (!keepExcel && !keepPdf) {
//             setMailError('Select at least one attachment (Excel or PDF).');
//             return;
//         }

//         // Open the Outlook tab during the user click so the browser allows it.
//         const outlookWindow = window.open('about:blank', '_blank');
//         if (!outlookWindow) {
//             setMailError('Please allow pop-ups for this site to open Outlook.');
//             return;
//         }

//         const btn = $('sendMailBtn');
//         btn.disabled = true;
//         btn.textContent = 'Preparing Outlook...';

//         try {
//             const accessToken = await getOutlookMsal();
//             const files = [];

//             if (keepExcel) files.push(await getEngineeringAttachment('ExportExcel'));
//             if (keepPdf) files.push(await getEngineeringAttachment('ExportPdf'));

//             for (const file of files) {
//                 if (file.blob.size > 3 * 1024 * 1024) {
//                     throw new Error(`${file.name} exceeds 3 MB. A Microsoft Graph upload session is required.`);
//                 }
//             }

//             const graphHeaders = {
//                 Authorization: `Bearer ${accessToken}`,
//                 'Content-Type': 'application/json'
//             };

//             const graphMessage = {
//                 subject,
//                 body: { contentType: 'Text', content: body },
//                 toRecipients: toEmails.map(address => ({ emailAddress: { address } })),
//                 ccRecipients: ccEmails.map(address => ({ emailAddress: { address } }))
//             };

//             const createResponse = await fetch('https://graph.microsoft.com/v1.0/me/messages', {
//                 method: 'POST',
//                 headers: graphHeaders,
//                 body: JSON.stringify(graphMessage)
//             });

//             if (!createResponse.ok) {
//                 throw new Error(`Outlook draft creation failed (${createResponse.status}): ${(await createResponse.text()).substring(0, 400)}`);
//             }

//             const draft = await createResponse.json();
//             if (!draft.id) throw new Error('Microsoft Graph did not return a draft ID.');

//             for (const file of files) {
//                 const attachmentResponse = await fetch(
//                     `https://graph.microsoft.com/v1.0/me/messages/${encodeURIComponent(draft.id)}/attachments`,
//                     {
//                         method: 'POST',
//                         headers: graphHeaders,
//                         body: JSON.stringify({
//                             '@odata.type': '#microsoft.graph.fileAttachment',
//                             name: file.name,
//                             contentType: file.contentType,
//                             contentBytes: await engineeringBlobToBase64(file.blob)
//                         })
//                     }
//                 );

//                 if (!attachmentResponse.ok) {
//                     throw new Error(`Attaching ${file.name} failed: ${(await attachmentResponse.text()).substring(0, 400)}`);
//                 }
//             }

//             const composeUrl = 'https://outlook.office.com/mail/deeplink/compose/' + encodeURIComponent(draft.id);
//             outlookWindow.location.replace(composeUrl);
//             closeMail();
//         } catch (err) {
//             if (!outlookWindow.closed) outlookWindow.close();
//             console.error('Engineering Outlook integration error:', err);
//             setMailError(err.message || 'Unable to prepare Outlook draft.');
//         } finally {
//             btn.disabled = false;
//             btn.textContent = 'Send Mail';
//         }
//     });
//     $('backBtnLink').href = '/Engineering/premium-calc.html?' + new URLSearchParams({ productId, quotationId, quoteId, Info: productId, QuotationID: quotationId, QuoteID: quoteId });

//     load();
// })();




(function () {
    'use strict'; const $ = id => document.getElementById(id); const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId') || 0), quotationId = Number(params.get('quotationId') || 0), productId = Number(params.get('productId') || 0);
    const base = '/EngineeringAboveGenerateSlip/'; let slip = null, recipientTimer = null;
    function getJwtHeaders() {
        const token = sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
        if (!token) throw new Error('JWT token missing. Please log in again.');
        return { Authorization: 'Bearer ' + token };
    }
    function handleUnauthorized(response) {
        if (response.status === 401) {
            sessionStorage.removeItem('authToken');
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Session expired. Please log in again.');
        }
    }
    const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const money = v => Number(v || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    function showError(msg) { $('errorBox').textContent = msg; $('errorBox').style.display = 'block'; window.scrollTo({ top: 0, behavior: 'smooth' }); }
    function hideError() { $('errorBox').style.display = 'none'; }
    function section(id, has) { $(id).style.display = has ? '' : 'none'; }
    window.toggleSection = function (id) { const s = $(id); if (!s) return; const content = s.querySelector('.content'), arrow = s.querySelector('.section-arrow'); const hide = getComputedStyle(content).display !== 'none'; content.style.display = hide ? 'none' : 'block'; s.classList.toggle('collapsed', hide); s.classList.toggle('expanded', !hide); if (arrow) arrow.innerHTML = hide ? '⌄' : '⌃'; };
    function fillRows(id, items, left, right) { $(id).innerHTML = (items || []).map(x => `<tr><td>${esc(x[left] || '')}</td><td>${esc(x[right] || '')}</td></tr>`).join(''); }
    function fillList(id, items) { $(id).innerHTML = (items || []).map(x => `<li>${esc(x)}</li>`).join(''); }
    function pick(obj, ...keys) { for (const key of keys) { const value = obj && obj[key]; if (value !== undefined && value !== null && String(value).trim() !== '') return String(value); } return ''; }
    function render(m) {
        slip = m; const uniqueNumber = pick(m, 'UniqueNumber', 'uniqueNumber', 'unique_Number'); if ($('uniqueNumber')) $('uniqueNumber').textContent = uniqueNumber || '';
        $('insuredName').textContent = m.insuredName || ''; $('address').innerHTML = esc(m.address || '').replace(/\r?\n/g, '<br>'); $('policyPeriod').textContent = m.policyPeriod || ''; $('projectPeriod').textContent = m.projectPeriod || ''; $('projectDescription').textContent = m.projectDescription || ''; $('projectCost').textContent = money(m.projectCost); $('occupancy').innerHTML = esc(m.occupancy || '').replace(/\r?\n/g, '<br>'); if ($('notesText')) $('notesText').textContent = pick(m, 'Notes', 'notes'); section('notesSection', !!pick(m, 'Notes', 'notes').trim());
        const loc = m.locations || []; $('locationsBody').innerHTML = loc.map(x => `<tr><td>${x.locationNo || ''}</td><td class="left">${esc(x.companyName)}</td><td class="left">${esc(x.occupancy)}</td><td>${esc(x.stateName)}</td><td>${esc(x.eqZone)}</td><td>${money(x.totalSI)}</td><td>${money(x.basicPremium)}</td><td>${money(x.stfiAmt)}</td><td>${money(x.eqAmt)}</td><td>${money(x.terrorismAmt)}</td><td>${money(x.totalPremium)}</td><td>${money(x.gstAmt)}</td><td>${money(x.finalPremium)}</td></tr>`).join('');
        const sums = { totalSI: m.totalSI, totalBasicPremium: m.totalBasicPremium, totalSTFI: m.totalSTFI, totalEQ: m.totalEQ, totalTerrorism: m.totalTerrorism, totalPremiumBeforeGST: m.totalPremiumBeforeGST, totalGST: m.totalGST, grandTotal: m.grandTotal }; $('totalSI').textContent = money(sums.totalSI); $('totalBasic').textContent = money(sums.totalBasicPremium); $('totalStfi').textContent = money(sums.totalSTFI); $('totalEq').textContent = money(sums.totalEQ); $('totalTerrorism').textContent = money(sums.totalTerrorism); $('totalBeforeGst').textContent = money(sums.totalPremiumBeforeGST); $('totalGst').textContent = money(sums.totalGST); $('grandTotal').textContent = money(sums.grandTotal);
        $('summaryCards').innerHTML = [['Basic Premium', sums.totalBasicPremium], ['STFI', sums.totalSTFI], ['Earthquake', sums.totalEQ], ['NatCat Total', m.totalNatCat], ['Terrorism', sums.totalTerrorism], ['Premium Before GST', sums.totalPremiumBeforeGST], ['GST', sums.totalGST], ['Grand Total', sums.grandTotal]].map((x, i) => `<div class="summary-card ${i === 7 ? 'grand-total' : ''}"><div class="label">${x[0]}</div><div class="value">₹ ${money(x[1])}</div></div>`).join(''); section('annexSection', loc.length > 0);
        $('projects').innerHTML = (m.projects || []).map(p => `<div class="claim-card"><div class="claim-card-title">${esc(p.projectName)}</div><table class="claim-table"><thead><tr><th>Sr. No.</th><th>Details</th><th>Inputs (in Cr.)</th></tr></thead><tbody>${(p.rows || []).map(r => `<tr class="${r.isTotal ? 'claim-total' : ''}"><td>${esc(r.srNo)}</td><td class="left">${esc(r.heading)}${r.remarks ? '<br>' + esc(r.remarks) : ''}</td><td>${money(r.amount)}</td></tr>`).join('')}</tbody></table></div>`).join(''); section('projectSection', (m.projects || []).length > 0);
        fillRows('addons', m.addons, 'name', 'value'); section('addonSection', (m.addons || []).length > 0); fillRows('clauses', m.clauses, 'name', 'value'); section('clauseSection', (m.clauses || []).length > 0); fillRows('deductibles', (m.deductibles || []).map(x => ({ ...x, value: pick(x, 'value', 'Value') || 'As Per Tariff' })), 'description', 'value'); section('deductibleSection', (m.deductibles || []).length > 0); fillList('specialConditions', m.specialConditions); section('specialSection', (m.specialConditions || []).length > 0); fillList('exclusions', m.exclusions); section('exclusionSection', (m.exclusions || []).length > 0);
        $('mailSubject').value = 'Engineering / Erection All Risk (EAR) - Quotation'; $('mailBody').value = 'Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n- Deductibles\n- Key terms, conditions, warranties, and exclusions\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.';
    }
    async function load() { if (quoteId <= 0 || quotationId <= 0) { showError('Quote ID and Quotation ID are required. Open this page from a saved quotation.'); return; } try { const r = await fetch(base + 'Data?' + new URLSearchParams({ quoteId, quotationId, productId }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' }); handleUnauthorized(r); if (!r.ok) throw new Error(await r.text() || 'Unable to load quotation.'); const m = await r.json(); render(m); if (params.get('mailsent') === 'true') { alert('Quotation has been sent to ' + (params.get('to') || 'recipient')); history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({ quoteId, quotationId, productId })); } if (params.get('print') === 'true') { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); setTimeout(() => window.print(), 250); } } catch (e) { showError(e.message || 'Error loading quotation data.'); } }
    async function exportFile(action) {
        if (!quoteId || !quotationId) { showError('Quote ID and Quotation ID are required.'); return; }
        try {
            const url = base + action + '?' + new URLSearchParams({ quoteId, quotationId, productId });
            const response = await fetch(url, { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' });
            handleUnauthorized(response);
            if (!response.ok) throw new Error(`${action} failed (${response.status}).`);
            const blob = await response.blob();
            const disposition = response.headers.get('Content-Disposition') || '';
            const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
            const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
            let fileName = plainName || `${action}_${quotationId}`;
            if (encodedName) { try { fileName = decodeURIComponent(encodedName); } catch { fileName = plainName || `${action}_${quotationId}`; } }
            const objectUrl = URL.createObjectURL(blob);
            const a = document.createElement('a'); a.href = objectUrl; a.download = fileName;
            document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(objectUrl);
        } catch (err) { showError(err.message || 'Export failed.'); }
    }
    $('excelBtn').onclick = () => exportFile('ExportExcel'); $('wordBtn').onclick = () => exportFile('ExportWord'); $('pdfBtn').onclick = () => exportFile('ExportPdf'); $('printBtn').onclick = () => { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); window.print(); }; $('logoutBtn').onclick = () => { sessionStorage.removeItem('authToken'); localStorage.removeItem('authToken'); sessionStorage.clear(); location.replace('/AdminLogin.html'); };
    function setMailError(message) { const el = $('mailError'); el.textContent = message || ''; el.hidden = !message; }
    function openMail() { setMailError(''); $('mailOverlay').hidden = false; $('mailPopup').hidden = false; $('mailOverlay').setAttribute('aria-hidden', 'false'); $('mailPopup').setAttribute('aria-hidden', 'false'); $('mailTo').focus(); }
    function closeMail() { $('mailOverlay').hidden = true; $('mailPopup').hidden = true; $('mailOverlay').setAttribute('aria-hidden', 'true'); $('mailPopup').setAttribute('aria-hidden', 'true'); document.querySelectorAll('.mail-suggestions').forEach(x => { x.hidden = true; x.replaceChildren(); }); }
    $('mailBtn').onclick = openMail; $('closeMail').onclick = closeMail; $('cancelMail').onclick = closeMail; $('mailOverlay').onclick = closeMail;
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMail(); });
    const recipientCache = new Map(), recipientRequests = new Map();
    function pick(obj, ...keys) { for (const k of keys) { if (obj && obj[k] != null && String(obj[k]).trim() !== '') return String(obj[k]); } return ''; }
    function appendRecipients(input, addresses) { const pieces = input.value.split(/[;,]/); pieces.pop(); const existing = pieces.map(x => x.trim()).filter(Boolean); const unique = new Map();[...existing, ...addresses].forEach(address => { const v = String(address || '').trim(); if (v) unique.set(v.toLowerCase(), v); }); input.value = unique.size ? [...unique.values()].join('; ') + '; ' : ''; const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (box) { box.hidden = true; box.replaceChildren(); } input.focus(); }
    function renderRecipients(input, rows) {
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; box.replaceChildren();
        const normalized = (rows || []).map(x => ({ email: pick(x, 'emailAddress', 'EmailAddress', 'email', 'Email').trim(), group: pick(x, 'groupName', 'GroupName', 'group', 'Group').trim(), name: pick(x, 'displayName', 'DisplayName', 'name', 'Name').trim() })).filter(x => x.email);
        const groups = new Map(); normalized.forEach(x => { if (!x.group) return; const key = x.group.toLowerCase(); if (!groups.has(key)) groups.set(key, { name: x.group, emails: new Map() }); groups.get(key).emails.set(x.email.toLowerCase(), x.email); });
        function addOption(title, detail, emails, isGroup) { const button = document.createElement('button'); button.type = 'button'; button.className = 'mail-suggestion' + (isGroup ? ' mail-group-suggestion' : ''); button.setAttribute('role', 'option'); const strong = document.createElement('strong'); strong.textContent = title; button.appendChild(strong); const small = document.createElement('small'); small.textContent = detail; button.appendChild(small); button.addEventListener('click', () => appendRecipients(input, emails)); box.appendChild(button); }
        groups.forEach(g => addOption('Group: ' + g.name, g.emails.size + ' email recipient(s) — select to add all', [...g.emails.values()], true));
        const unique = new Map(); normalized.forEach(x => { if (!unique.has(x.email.toLowerCase())) unique.set(x.email.toLowerCase(), x); });
        unique.forEach(x => addOption(x.name ? x.name + ' <' + x.email + '>' : x.email, x.group || 'Email recipient', [x.email], false));
        box.hidden = box.childElementCount === 0;
    }
    async function searchRecipients(input) {
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; const term = input.value.split(/[;,]/).pop().trim(); if (term.length < 2) { box.replaceChildren(); box.hidden = true; return; } const key = term.toLowerCase(); if (recipientCache.has(key)) { renderRecipients(input, recipientCache.get(key)); return; }
        const previous = recipientRequests.get(input.id); if (previous) previous.abort(); const controller = new AbortController(); recipientRequests.set(input.id, controller);
        try { const r = await fetch(base + 'email-recipients?' + new URLSearchParams({ searchTerm: term }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store', signal: controller.signal }); handleUnauthorized(r); if (!r.ok) throw new Error('Recipient search failed.'); const data = await r.json(); if (input.value.split(/[;,]/).pop().trim().toLowerCase() !== key) return; const rows = Array.isArray(data) ? data : []; recipientCache.set(key, rows); if (recipientCache.size > 50) recipientCache.delete(recipientCache.keys().next().value); renderRecipients(input, rows); } catch (err) { if (err.name !== 'AbortError') { box.replaceChildren(); const item = document.createElement('div'); item.className = 'mail-suggestion'; item.textContent = 'Unable to search email recipients. You can still type an email address manually.'; box.appendChild(item); box.hidden = false; } }
    }
    [['mailTo', 'acListTo'], ['mailCc', 'acListCC']].forEach(([inputId]) => $(inputId).addEventListener('input', () => { clearTimeout(recipientTimer); recipientTimer = setTimeout(() => searchRecipients($(inputId)), 250); }));
    document.addEventListener('click', e => { if (!e.target.closest('.mail-recipient-wrap')) document.querySelectorAll('.mail-suggestions').forEach(x => x.hidden = true); });
    document.querySelectorAll('[data-remove]').forEach(b => b.onclick = () => $(b.dataset.remove).checked = false);


    async function getOutlookMsal() {
        function loadScriptOnce(src) {
            return new Promise((resolve, reject) => {
                const existing = [...document.scripts].find(script => script.src === new URL(src, location.href).href);
                if (existing) {
                    if (existing.dataset.loaded === 'true') return resolve();
                    existing.addEventListener('load', resolve, { once: true });
                    existing.addEventListener('error', () => reject(new Error('Could not load script: ' + src)), { once: true });
                    return;
                }

                const script = document.createElement('script');
                script.src = src;
                script.async = true;
                script.onload = () => {
                    script.dataset.loaded = 'true';
                    resolve();
                };
                script.onerror = () => reject(new Error('Could not load script: ' + src));
                document.head.appendChild(script);
            });
        }

        if (!window.msal) {
            await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
        }
        if (!window.msal) {
            throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');
        }

        if (!window.msalReady && !window.msalInstance) {
            await loadScriptOnce('/js/msal-config.js?v=20261015-1');
        }
        if (window.msalReady) {
            await window.msalReady;
        }

        const msal = window.msalInstance;
        if (!msal || typeof msal.getAllAccounts !== 'function') {
            throw new Error('MSAL is not initialized. Check /js/msal-config.js and its Azure Entra configuration.');
        }

        let account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) {
            const result = await msal.loginPopup({ scopes: ['User.Read', 'Mail.ReadWrite'] });
            account = result.account;
            if (account) msal.setActiveAccount(account);
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

        let tokenResult;
        try {
            tokenResult = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.ReadWrite'] });
        } catch {
            tokenResult = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.ReadWrite'] });
        }
        if (!tokenResult?.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
        return tokenResult.accessToken;
    }

    async function getEngineeringAttachment(action) {
        const url = base + action + '?' + new URLSearchParams({
            quoteId,
            quotationId,
            productId
        });

        const response = await fetch(url, {
            credentials: 'same-origin',
            headers: getJwtHeaders(),
            cache: 'no-store'
        });

        handleUnauthorized(response);

        if (!response.ok) {
            throw new Error(
                `${action} failed (${response.status}).`
            );
        }

        const blob = await response.blob();

        if (!blob.size) {
            throw new Error(`${action} returned an empty file.`);
        }

        const disposition =
            response.headers.get('Content-Disposition') || '';

        const encodedName =
            /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];

        const plainName =
            /filename="?([^";]+)"?/i.exec(disposition)?.[1];

        let fileName = plainName;

        if (encodedName) {
            try {
                fileName = decodeURIComponent(encodedName);
            } catch {
                fileName = plainName;
            }
        }

        const isExcel = action === 'ExportExcel';

        return {
            name: fileName ||
                `Engineering_Above_Risk_${quotationId}.${isExcel ? 'xlsx' : 'pdf'}`,
            contentType: isExcel
                ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                : 'application/pdf',
            blob
        };
    }

    function engineeringBlobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();

            reader.onload = () => {
                const result = reader.result;
                resolve(result.substring(result.indexOf(',') + 1));
            };

            reader.onerror = () => {
                reject(new Error('Unable to read attachment.'));
            };

            reader.readAsDataURL(blob);
        });
    }

    $('mailForm').addEventListener('submit', async e => {
        e.preventDefault();
        setMailError('');

        const to = $('mailTo').value.trim();
        const cc = $('mailCc').value.trim();
        const subject = $('mailSubject').value.trim();
        const body = $('mailBody').value;
        const emailRe = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        const normalizeEmails = value =>
            value.split(/[;,]/).map(x => x.trim()).filter(Boolean);
        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);

        if (!toEmails.length || !toEmails.every(email => emailRe.test(email))) {
            setMailError('Please enter a valid To email address or select a recipient group.');
            $('mailTo').focus();
            return;
        }

        if (!ccEmails.every(email => emailRe.test(email))) {
            setMailError('Please enter valid CC email address(es).');
            $('mailCc').focus();
            return;
        }

        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        const duplicateCc = [...new Set(
            ccEmails.filter(email => toSet.has(email.toLowerCase()))
        )];

        if (duplicateCc.length) {
            setMailError(`${duplicateCc.join(', ')} ${duplicateCc.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`);
            $('mailCc').focus();
            return;
        }

        if (!subject) {
            setMailError('Please enter the email subject.');
            $('mailSubject').focus();
            return;
        }

        if (!quoteId || !quotationId) {
            setMailError('Quote ID and Quotation ID are required. Reopen Generate Slip from the saved quotation.');
            return;
        }

        const keepExcel = $('keepExcel').checked;
        const keepPdf = $('keepPdf').checked;
        if (!keepExcel && !keepPdf) {
            setMailError('Select at least one attachment (Excel or PDF).');
            return;
        }

        // Open the Outlook tab during the user click so the browser allows it.
        const outlookWindow = window.open('about:blank', '_blank');
        if (!outlookWindow) {
            setMailError('Please allow pop-ups for this site to open Outlook.');
            return;
        }

        const btn = $('sendMailBtn');
        btn.disabled = true;
        btn.textContent = 'Preparing Outlook...';

        try {
            const accessToken = await getOutlookMsal();
            const files = [];

            if (keepExcel) files.push(await getEngineeringAttachment('ExportExcel'));
            if (keepPdf) files.push(await getEngineeringAttachment('ExportPdf'));

            for (const file of files) {
                if (file.blob.size > 3 * 1024 * 1024) {
                    throw new Error(`${file.name} exceeds 3 MB. A Microsoft Graph upload session is required.`);
                }
            }

            const graphHeaders = {
                Authorization: `Bearer ${accessToken}`,
                'Content-Type': 'application/json'
            };

            const graphMessage = {
                subject,
                body: { contentType: 'Text', content: body },
                toRecipients: toEmails.map(address => ({ emailAddress: { address } })),
                ccRecipients: ccEmails.map(address => ({ emailAddress: { address } }))
            };

            const createResponse = await fetch('https://graph.microsoft.com/v1.0/me/messages', {
                method: 'POST',
                headers: graphHeaders,
                body: JSON.stringify(graphMessage)
            });

            if (!createResponse.ok) {
                throw new Error(`Outlook draft creation failed (${createResponse.status}): ${(await createResponse.text()).substring(0, 400)}`);
            }

            const draft = await createResponse.json();
            if (!draft.id) throw new Error('Microsoft Graph did not return a draft ID.');

            for (const file of files) {
                const attachmentResponse = await fetch(
                    `https://graph.microsoft.com/v1.0/me/messages/${encodeURIComponent(draft.id)}/attachments`,
                    {
                        method: 'POST',
                        headers: graphHeaders,
                        body: JSON.stringify({
                            '@odata.type': '#microsoft.graph.fileAttachment',
                            name: file.name,
                            contentType: file.contentType,
                            contentBytes: await engineeringBlobToBase64(file.blob)
                        })
                    }
                );

                if (!attachmentResponse.ok) {
                    throw new Error(`Attaching ${file.name} failed: ${(await attachmentResponse.text()).substring(0, 400)}`);
                }
            }

            const composeUrl = 'https://outlook.office.com/mail/deeplink/compose/' + encodeURIComponent(draft.id);
            outlookWindow.location.replace(composeUrl);
            closeMail();
        } catch (err) {
            if (!outlookWindow.closed) outlookWindow.close();
            console.error('Engineering Outlook integration error:', err);
            setMailError(err.message || 'Unable to prepare Outlook draft.');
        } finally {
            btn.disabled = false;
            btn.textContent = 'Send Mail';
        }
    });
    $('backBtnLink').href = '/Engineering/premium-calc.html?' + new URLSearchParams({ productId, quotationId, quoteId, Info: productId, QuotationID: quotationId, QuoteID: quoteId });

    load();
})();