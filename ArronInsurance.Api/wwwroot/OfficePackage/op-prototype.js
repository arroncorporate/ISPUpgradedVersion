(function () {
  // ---------- dummy data (from Office Package - ARRON HOUSE - Feb-2026) ----------
  var S = {
    step: 1, one: false, visited: { 1: true },
    client: { name: 'ARRON INSURANCE BROKERS PRIVATE LIMITED', gst: '24AABCU9935A1ZH',
      address: 'Arron House, House No.2, Block-E, KP Epitome, Nr. Siddhivikas Tower, Makarba, Ahmedabad',
      insurer: 'Iffco Tokio GIC Ltd', expPolicy: '47E32929', from: '2026-02-27', to: '2027-02-26',
      occupancy: 'Office', claims: 'NIL' },
    locations: [
      { name: 'Arron House', city: 'Ahmedabad', state: 'Gujarat', occ: 'Office', own: 'Owned', bldg: 50000000, cont: 100000000 },
      { name: 'Surat Branch', city: 'Surat', state: 'Gujarat', occ: 'Office', own: 'Rented', bldg: 0, cont: 5400000 }
    ],
    // key, group, label, SI, rate (per mille), discount %, on, source
    covers: [
      { k: 'fb', g: 'Fire and allied perils', l: 'Building (incl. boundary wall, roads, plinth)', si: 50000000, r: 0.25, d: 100, on: 1, src: 'loc' },
      { k: 'ff', g: 'Fire and allied perils', l: 'Furniture, fixtures, fittings, AC, office equipment', si: 100000000, r: 0.25, d: 100, on: 1, src: 'loc' },
      { k: 'stfi', g: 'Fire and allied perils', l: 'Add-on: STFI', si: 150000000, r: 0.22, d: 0, on: 1, src: 'fire' },
      { k: 'eq', g: 'Fire and allied perils', l: 'Add-on: Earthquake', si: 150000000, r: 0.1, d: 0, on: 1, src: 'fire' },
      { k: 'bur', g: 'Other sections', l: 'Burglary and house-breaking incl. theft', si: 100000000, r: 0.5, d: 98.5, on: 1, src: 'cont' },
      { k: 'eei', g: 'Other sections', l: 'EEI (as per attached list)', si: 1741560, r: 0.25, d: 0, on: 1, src: 'list' },
      { k: 'mbd', g: 'Other sections', l: 'MBD - AC and refrigerator', si: 3020932, r: 0.25, d: 0, on: 1, src: 'list' },
      { k: 'sol', g: 'Other sections', l: 'Solar', si: 388555, r: 0.25, d: 0, on: 1, src: 'list' },
      { k: 'ac', g: 'Other sections', l: 'AC', si: 2989933, r: 0.25, d: 0, on: 1, src: 'list' },
      { k: 'ar', g: 'Other sections', l: 'All risk - laptop and mobile', si: 6347700, r: 12.5, d: 95, on: 1, src: 'list' },
      { k: 'pg', g: 'Other sections', l: 'Plate glass', si: 712924, r: 10, d: 95, on: 1, src: 'list' },
      { k: 'fg', g: 'Other sections', l: 'Fidelity guarantee', si: 10000000, r: 0.6, d: 95, on: 1 },
      { k: 'mit', g: 'Money', l: 'Money in transit', si: 5000000, r: 3, d: 95, on: 1 },
      { k: 'cis', g: 'Money', l: 'Cash in safe', si: 5000000, r: 3, d: 95, on: 1 },
      { k: 'cit', g: 'Money', l: 'Cash in till', si: 5000000, r: 3, d: 95, on: 1 },
      { k: 'bag', g: 'Other sections', l: 'Baggage', si: 0, r: 2.75, d: 0, on: 0 },
      { k: 'pl', g: 'Liability', l: 'Public liability (AOA : AOY - 1:1)', si: 2500000, r: 1.5, d: 50, on: 1 }
    ],
    clauses: [
      ['Earthquake clause', 1], ['STFI clause', 1], ['Designation of property clause', 1], ['Local authority clause', 1],
      ['Reinstatement value clause', 1], ['Held in trust clause', 1], ['Terrorism not covered', 1],
      ['Sanction and embargo clause', 0], ['Cyber exclusion clause', 0], ['Communicable disease exclusion', 0]
    ].map(function (c) { return { n: c[0], on: c[1] }; }),
    addons: [
      ['Omission to insure', '5%'], ['Escalation', '5%'], ['Architects, surveyors fees', '5,00,00,000'], ['Debris removal', '5,00,00,000'],
      ['Impact damage', '5,00,00,000'], ['Deliberate damage', '5,00,00,000'], ['Landscaping', '5,00,00,000'], ['Minor works', '5,00,00,000'],
      ['Fire fighting expenses', '5,00,00,000'], ['Loss of valuable documents', '5,00,00,000'], ['Self survey up to 5 lacs', '5,00,000'], ['Waiver of under insurance', '5,00,00,000']
    ].map(function (a, i) { return { n: a[0], lim: a[1], on: i < 4 }; })
  };
  var STEPS = ['Client and policy', 'Locations', 'Covers and sums insured', 'Rates and discounts', 'Clauses and add-ons', 'Review and slip'];

  // ---------- helpers ----------
  var $ = function (id) { return document.getElementById(id); };
  var inr = function (n) { return Math.round(n).toLocaleString('en-IN'); };
  var num = function (v) { return parseFloat(String(v).replace(/,/g, '')) || 0; };
  var fin = function (c) { return c.r * (1 - c.d / 100); };
  var prem = function (c) { return c.on ? c.si * fin(c) / 1000 : 0; };
  function totals() {
    var t = 0; S.covers.forEach(function (c) { t += prem(c); });
    var gst = t * 0.18; return { t: t, gst: gst, net: t + gst };
  }
  function toast(m) { var e = $('toast'); e.textContent = m; e.className = 'toast show'; setTimeout(function () { e.className = 'toast'; }, 1800); }
  function cv(k) { return S.covers.filter(function (c) { return c.k === k; })[0]; }
  function syncFromLocations() {
    var b = 0, c = 0; S.locations.forEach(function (l) { b += l.bldg; c += l.cont; });
    cv('fb').si = b; cv('ff').si = c; cv('bur').si = c;
    cv('stfi').si = cv('eq').si = b + c;
  }
  function esc(s) { return String(s).replace(/"/g, '&quot;'); }

  // ---------- step renderers ----------
  function s1() {
    var c = S.client;
    return '<div class="card"><h2>Client and policy</h2><p class="sub">Basic details. Expiring policy is optional.</p><div class="grid">' +
      f('Insured name', 'name', c.name) + f('GST no', 'gst', c.gst) +
      f('Policy from', 'from', c.from, 'date') + f('Policy to', 'to', c.to, 'date') +
      f('Expiring insurer', 'insurer', c.insurer) + f('Expiring policy no', 'expPolicy', c.expPolicy) +
      '<div><label>Occupancy</label><select data-c="occupancy">' + ['Office', 'Dwelling', 'Laboratory', 'Warehouse'].map(function (o) { return '<option' + (o === c.occupancy ? ' selected' : '') + '>' + o + '</option>'; }).join('') + '</select></div>' +
      f('Claims in last 3 years', 'claims', c.claims) + '</div>' +
      '<div style="margin-top:12px"><label>Communication address</label><textarea rows="2" data-c="address">' + c.address + '</textarea></div></div>';
  }
  function f(l, k, v, t) { return '<div><label>' + l + '</label><input type="' + (t || 'text') + '" data-c="' + k + '" value="' + esc(v) + '"></div>'; }

  function s2() {
    var h = '<div class="card"><h2>Locations</h2><p class="sub">One row per risk location. Building and contents feed the cover step automatically.</p>' +
      '<div class="drop">Have many locations? <button class="btn sm" id="imp">Import Excel</button> <button class="btn sm" id="tpl">Download template</button></div>' +
      '<table><tr><th>Location</th><th>City</th><th>Occupancy</th><th>Ownership</th><th class="num">Building (Rs.)</th><th class="num">Contents (Rs.)</th><th></th></tr>';
    S.locations.forEach(function (l, i) {
      h += '<tr><td><input data-l="' + i + '.name" value="' + esc(l.name) + '"></td><td><input data-l="' + i + '.city" value="' + esc(l.city) + '"></td>' +
        '<td><select data-l="' + i + '.occ">' + ['Office', 'Guest house', 'Laboratory'].map(function (o) { return '<option' + (o === l.occ ? ' selected' : '') + '>' + o + '</option>'; }).join('') + '</select></td>' +
        '<td><select data-l="' + i + '.own">' + ['Owned', 'Rented'].map(function (o) { return '<option' + (o === l.own ? ' selected' : '') + '>' + o + '</option>'; }).join('') + '</select></td>' +
        '<td><input class="n" data-l="' + i + '.bldg" value="' + inr(l.bldg) + '"></td><td><input class="n" data-l="' + i + '.cont" value="' + inr(l.cont) + '"></td>' +
        '<td><button class="btn sm" data-del="' + i + '">Remove</button></td></tr>';
    });
    h += '</table><div style="margin-top:10px"><button class="btn sm" id="addloc">+ Add location</button></div></div>';
    return h;
  }

  function s3() {
    var h = '<div class="card"><h2>Covers and sums insured</h2><p class="sub">Switch covers on or off. Items tagged auto follow your locations.</p><table>' +
      '<tr><th style="width:56px">On</th><th>Cover</th><th style="width:70px">Source</th><th class="num" style="width:170px">Sum insured (Rs.)</th></tr>';
    var g = '';
    S.covers.forEach(function (c, i) {
      if (c.g !== g) { g = c.g; h += '<tr class="sec"><td colspan="4">' + g + '</td></tr>'; }
      var tag = c.src === 'list' ? '<span class="tag w">asset list</span>' : c.src ? '<span class="tag ok">auto</span>' : '<span class="tag">manual</span>';
      var auto = c.src === 'loc' || c.src === 'cont' || c.src === 'fire';
      h += '<tr class="' + (c.on ? '' : 'row-off') + '"><td><button class="sw ' + (c.on ? 'on' : '') + '" data-sw="' + i + '" aria-label="toggle"></button></td><td>' + c.l + '</td><td>' + tag + '</td>' +
        '<td><input class="n" data-si="' + i + '" value="' + inr(c.si) + '"' + (auto ? ' readonly title="Calculated from locations"' : '') + '></td></tr>';
    });
    return h + '</table></div>';
  }

  function s4() {
    var h = '<div class="card"><h2>Rates and discounts</h2><p class="sub">Rate is per mille. Final rate = rate x (1 - discount). Premium = sum insured x final rate / 1000.</p><table>' +
      '<tr><th>Cover</th><th class="num">Sum insured</th><th class="num" style="width:80px">Rate</th><th class="num" style="width:80px">Disc %</th><th class="num">Final rate</th><th class="num">Premium</th></tr>';
    S.covers.forEach(function (c, i) {
      if (!c.on) return;
      h += '<tr><td>' + c.l + '</td><td class="num">' + inr(c.si) + '</td><td><input class="n" data-r="' + i + '" value="' + c.r + '"></td><td><input class="n" data-d="' + i + '" value="' + c.d + '"></td>' +
        '<td class="num" id="fr' + i + '">' + fin(c).toFixed(4) + '</td><td class="num" id="pr' + i + '">' + inr(prem(c)) + '</td></tr>';
    });
    var t = totals();
    return h + '<tr><td colspan="5" style="text-align:right;font-weight:600">Total premium</td><td class="num" style="font-weight:600" id="tp">' + inr(t.t) + '</td></tr></table></div>';
  }

  function s5() {
    var h = '<div class="card"><h2>Standard clauses</h2><p class="sub">Common ones are pre-selected.</p>';
    S.clauses.forEach(function (c, i) { h += '<label class="clause" style="color:var(--ink);font-size:14px;margin:0"><input type="checkbox" data-cl="' + i + '"' + (c.on ? ' checked' : '') + '> ' + c.n + '</label>'; });
    h += '</div><div class="card"><h2>Add-on covers</h2><p class="sub">Tap to include. Limits can be edited. Ambuja RFQ lists about 50 of these.</p>';
    S.addons.forEach(function (a, i) {
      h += '<div class="clause"><input type="checkbox" data-ad="' + i + '"' + (a.on ? ' checked' : '') + '> <span>' + a.n + '</span><input class="lim n" data-al="' + i + '" value="' + esc(a.lim) + '"></div>';
    });
    return h + '</div>';
  }

  function s6() {
    var t = totals(), c = S.client, bad = issues();
    var h = '<div class="card"><h2>Review and slip</h2><p class="sub">Check everything, then generate.</p>' +
      (bad.length ? '<div class="alert">' + bad.join('<br>') + '</div>' : '<div class="good">All checks passed. Ready to generate.</div>') +
      '<table class="slip"><tr><th colspan="5" style="text-align:center">Placement slip - Office Package Policy</th></tr>' +
      '<tr><td colspan="5"><b>Insured:</b> ' + c.name + '<br><b>Period:</b> ' + c.from + ' to ' + c.to + ' &nbsp; <b>Expiring:</b> ' + c.insurer + ' ' + c.expPolicy + '</td></tr>' +
      '<tr><th>Risk section</th><th>Sum insured</th><th>Rate</th><th>Disc %</th><th>Premium</th></tr>';
    S.covers.forEach(function (x) { if (x.on) h += '<tr><td>' + x.l + '</td><td style="text-align:right">' + inr(x.si) + '</td><td style="text-align:right">' + x.r + '</td><td style="text-align:right">' + x.d + '</td><td style="text-align:right">' + inr(prem(x)) + '</td></tr>'; });
    h += '<tr><td colspan="4"><b>Total</b></td><td style="text-align:right"><b>' + inr(t.t) + '</b></td></tr><tr><td colspan="4">GST 18%</td><td style="text-align:right">' + inr(t.gst) + '</td></tr>' +
      '<tr><td colspan="4"><b>Net payable premium</b></td><td style="text-align:right"><b>' + inr(t.net) + '</b></td></tr></table>' +
      '<div style="margin-top:12px;display:flex;gap:8px;flex-wrap:wrap"><button class="btn p" data-act="Quotation saved">Save quotation</button>' +
      '<button class="btn" data-act="Slip downloaded (Excel)">Slip - Excel</button><button class="btn" data-act="Slip downloaded (Word)">Slip - Word</button>' +
      '<button class="btn" data-act="Slip downloaded (PDF)">Slip - PDF</button><button class="btn" data-act="RFQ generated">Generate RFQ</button><button class="btn s" data-act="Mail sent to insurers">Send mail</button></div></div>';
    return h;
  }
  function issues() {
    var b = [];
    if (!S.client.name.trim()) b.push('Insured name is missing.');
    if (S.client.to <= S.client.from) b.push('Policy end date must be after the start date.');
    if (!S.locations.length) b.push('Add at least one location.');
    S.covers.forEach(function (c) { if (c.on && c.si <= 0) b.push('"' + c.l + '" is on but has no sum insured.'); });
    return b;
  }

  // ---------- shell ----------
  var R = [null, s1, s2, s3, s4, s5, s6];
  S.open = { 1: 1, 2: 1, 3: 1, 4: 1, 5: 0, 6: 1 };
  function status(i) {
    var c = S.client;
    if (i === 1) return (c.name.trim() && c.to > c.from) ? ['ok', 'Complete'] : ['w', 'Needs details'];
    if (i === 2) return S.locations.length ? ['ok', S.locations.length + ' location' + (S.locations.length > 1 ? 's' : '')] : ['w', 'Add a location'];
    if (i === 3) { var z = S.covers.filter(function (x) { return x.on && x.si <= 0; }).length; return z ? ['w', z + ' missing SI'] : ['ok', S.covers.filter(function (x) { return x.on; }).length + ' covers on']; }
    if (i === 4) return ['ok', 'Rs. ' + inr(totals().t)];
    if (i === 5) return ['', S.clauses.filter(function (x) { return x.on; }).length + ' clauses, ' + S.addons.filter(function (x) { return x.on; }).length + ' add-ons'];
    var n = issues().length; return n ? ['w', n + ' issue' + (n > 1 ? 's' : '')] : ['ok', 'Ready'];
  }
  function badge(i) { var s = status(i); return '<span class="tag ' + s[0] + '" data-st="' + i + '">' + s[1] + '</span>'; }
  function refreshBadges() {
    for (var i = 1; i <= 6; i++) { var s = status(i); document.querySelectorAll('[data-st="' + i + '"]').forEach(function (e) { e.className = 'tag ' + s[0]; e.textContent = s[1]; }); }
  }
  function render() {
    syncFromLocations();
    $('stepper').innerHTML = STEPS.map(function (n, i) {
      return '<button data-jump="' + (i + 1) + '"><b>' + (i + 1) + '</b>' + n + ' ' + badge(i + 1) + '</button>';
    }).join('');
    var h = '';
    for (var i = 1; i <= 6; i++) {
      h += '<section class="acc' + (S.open[i] ? ' open' : '') + '" id="sec-' + i + '"><button class="acc-h" data-tog="' + i + '"><span class="num">' + i + '</span><span class="ttl">' + STEPS[i - 1] + '</span>' + badge(i) + '<span class="chev">&#9662;</span></button>' +
        '<div class="acc-b">' + R[i]() + '</div></section>';
    }
    $('main').innerHTML = h; side();
  }
  function side() {
    refreshBadges();
    var t = totals(), on = S.covers.filter(function (c) { return c.on; }).length;
    $('side').innerHTML = '<h2 style="font-size:14px;margin:0 0 8px">Live summary</h2>' +
      line('Insured', S.client.name.split(' ').slice(0, 2).join(' ')) + line('Locations', S.locations.length) +
      line('Fire SI', (cv('stfi').si / 10000000).toFixed(2) + ' Cr') + line('Covers on', on + ' of ' + S.covers.length) +
      line('Premium', 'Rs. ' + inr(t.t)) + line('GST 18%', 'Rs. ' + inr(t.gst)) +
      '<div class="line tot"><span>Payable</span><span>Rs. ' + inr(t.net) + '</span></div>' +
      '<p style="font-size:11px;color:var(--mut);margin:8px 0 0">With the default data this matches the Feb-2026 slip: Rs. 70,250.</p>';
  }
  function line(a, b) { return '<div class="line"><span>' + a + '</span><span>' + b + '</span></div>'; }

  // ---------- events ----------
  document.addEventListener('click', function (e) {
    var t = e.target, v;
    var tg = t.closest && t.closest('[data-tog]'), jp = t.closest && t.closest('[data-jump]');
    if (tg) { v = tg.getAttribute('data-tog'); S.open[v] = S.open[v] ? 0 : 1; tg.parentNode.classList.toggle('open', !!S.open[v]); }
    else if (jp) { v = jp.getAttribute('data-jump'); S.open[v] = 1; render(); $('sec-' + v).scrollIntoView({ behavior: 'smooth', block: 'start' }); }
    else if (t.id === 'm-exp') { for (var k = 1; k <= 6; k++) S.open[k] = 1; render(); }
    else if (t.id === 'm-col') { for (var k2 = 1; k2 <= 6; k2++) S.open[k2] = 0; render(); }
    else if ((v = t.getAttribute('data-sw'))) { S.covers[v].on = S.covers[v].on ? 0 : 1; render(); }
    else if ((v = t.getAttribute('data-del'))) { S.locations.splice(+v, 1); render(); }
    else if (t.id === 'addloc') { S.locations.push({ name: 'New location', city: '', state: '', occ: 'Office', own: 'Rented', bldg: 0, cont: 0 }); render(); }
    else if (t.id === 'imp') {
      S.locations.push({ name: 'Mumbai Office', city: 'Mumbai', state: 'Maharashtra', occ: 'Office', own: 'Owned', bldg: 157585600, cont: 17715146 },
        { name: 'Pune Office', city: 'Pune', state: 'Maharashtra', occ: 'Office', own: 'Rented', bldg: 0, cont: 5940000 });
      render(); toast('2 rows imported from sample file');
    }
    else if (t.id === 'tpl') toast('Template download (dummy)');
    else if ((v = t.getAttribute('data-act'))) toast(v);
  });
  document.addEventListener('input', function (e) {
    var t = e.target, v;
    if ((v = t.getAttribute('data-c'))) S.client[v] = t.value;
    else if ((v = t.getAttribute('data-l'))) { var p = v.split('.'), l = S.locations[p[0]]; l[p[1]] = (p[1] === 'bldg' || p[1] === 'cont') ? num(t.value) : t.value; syncFromLocations(); }
    else if ((v = t.getAttribute('data-si'))) S.covers[v].si = num(t.value);
    else if ((v = t.getAttribute('data-r'))) { S.covers[v].r = num(t.value); upd(v); }
    else if ((v = t.getAttribute('data-d'))) { S.covers[v].d = num(t.value); upd(v); }
    else if ((v = t.getAttribute('data-cl'))) S.clauses[v].on = t.checked;
    else if ((v = t.getAttribute('data-ad'))) S.addons[v].on = t.checked;
    else if ((v = t.getAttribute('data-al'))) S.addons[v].lim = t.value;
    side();
  });
  document.addEventListener('change', function (e) { var t = e.target; if (t.getAttribute('data-l') && /\.(bldg|cont)$/.test(t.getAttribute('data-l'))) render(); if (t.getAttribute('data-si')) render(); });
  function upd(i) {
    var c = S.covers[i], a = $('fr' + i), b = $('pr' + i), tp = $('tp');
    if (a) a.textContent = fin(c).toFixed(4); if (b) b.textContent = inr(prem(c)); if (tp) tp.textContent = inr(totals().t);
  }
  render();
})();
