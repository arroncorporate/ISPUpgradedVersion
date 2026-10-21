(function(){
const $=id=>document.getElementById(id);
const auth=()=>{const t=sessionStorage.getItem('authToken')||'';return t?{Authorization:'Bearer '+t}:{}};
const loginId=sessionStorage.getItem('loginId')||sessionStorage.getItem('OTPUserID')||'';
if(!loginId){location.replace('/AdminLogin.html');return;}
$('welcomeUser').textContent='Welcome';
$('logoutBtn').onclick=()=>{sessionStorage.clear();location.href='/AdminLogin.html';};
const months=['January','February','March','April','May','June','July','August','September','October','November','December'];
months.forEach((m,i)=>{const o=document.createElement('option');o.value=i+1;o.textContent=m;$('month').appendChild(o);});
$('year').value=new Date().getFullYear();
function msg(t){$('status').textContent=t;}
function render(rows){$('rows').replaceChildren();if(!Array.isArray(rows)||!rows.length){$('rows').innerHTML='<tr><td colspan="5">No quotations returned. Check the Engineering API response.</td></tr>';return;}
rows.forEach(q=>{const tr=document.createElement('tr');const quote=q.quoteId??q.QuoteId??q.quoteID??'';const quotation=q.quotationId??q.QuotationId??'';const insured=q.insuredName??q.InsuredName??q.name??'';const date=q.createdDate??q.CreatedDate??q.generateDate??'';[quote,quotation,insured,date?String(date).slice(0,10):''].forEach(v=>{const td=document.createElement('td');td.textContent=v;tr.appendChild(td)});const td=document.createElement('td');td.innerHTML='<button class="cgl-secondary-btn edit">Edit</button> <button class="cgl-primary-btn slip">Generate Slip</button>';td.querySelector('.edit').onclick=()=>location.href='/Engineering/premium-calc.html?quoteId='+encodeURIComponent(quote)+'&quotationId='+encodeURIComponent(quotation)+'&productId=0';td.querySelector('.slip').onclick=()=>location.href='/Engineering/generate-slip.html?quoteId='+encodeURIComponent(quote)+'&quotationId='+encodeURIComponent(quotation)+'&productId=0';tr.appendChild(td);$('rows').appendChild(tr);});}
$('searchBtn').onclick=async()=>{msg('Loading quotations…');try{const url='/EngineeringAboveRiskQuotation/ApiList?month='+encodeURIComponent($('month').value)+'&year='+encodeURIComponent($('year').value)+'&name='+encodeURIComponent($('insured').value)+'&generateDate='+encodeURIComponent($('generateDate').value);const r=await fetch(url,{headers:auth()});const t=await r.text();if(!r.ok)throw Error(t||('HTTP '+r.status));let d=JSON.parse(t);render(Array.isArray(d)?d:(d.quotations||d.rows||d.data||[]));msg('');}catch(e){msg('Could not load quotations: '+e.message);}}
$('resetBtn').onclick=()=>{$('month').value='';$('year').value=new Date().getFullYear();$('insured').value='';$('generateDate').value='';$('rows').innerHTML='<tr><td colspan="5">Click Search to load quotations.</td></tr>';msg('');};
const p=new URLSearchParams(location.search);['month','year','insured','generateDate'].forEach(k=>{if(p.has(k))$(k).value=p.get(k)});if(p.has('autoLoad'))$('searchBtn').click();
})();