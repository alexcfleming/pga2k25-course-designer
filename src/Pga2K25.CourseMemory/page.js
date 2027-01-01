(() => {
  const data = JSON.parse(document.getElementById('data').textContent);
  const cards = [...document.querySelectorAll('.q')];
  if (!cards.length) return;
  const count = document.getElementById('count'), save = document.getElementById('save'), copy = document.getElementById('copy');
  const handover = document.getElementById('handover'), text = document.getElementById('text');
  const today = () => { const d = new Date(), p = n => String(n).padStart(2, '0'); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`; };
  const read = c => ({
    skipped: c.classList.contains('skipped'),
    verdict: c.querySelector('[type=radio]:checked')?.value ?? '',
    reasons: [...c.querySelectorAll('[type=checkbox]:checked')].map(x => x.value),
    words: c.querySelector('[data-words]').value.trim(),
  });
  const given = () => cards.map((c, i) => ({ ...data.questions[i], ...read(c) })).filter(a => !a.skipped && a.verdict);
  // The file holds every earlier answer too, so one file is the whole memory.
  const file = () => JSON.stringify({ ...data.memory, answers: [...data.memory.answers, ...given().map(({ skipped, ...a }) => ({ ...a, answeredOn: today() }))] }, null, 2);

  function update() {
    const all = cards.map(read), n = given().length;
    const loose = all.filter(a => !a.skipped && !a.verdict && (a.reasons.length || a.words)).length;
    count.textContent = loose ? `${n ? `${n} answered. ` : ''}${loose === 1 ? 'One reason needs' : `${loose} reasons need`} On purpose, Still trying or Oops before it can be saved`
      : n ? `${n} of ${cards.length} answered` : 'No answers yet';
    save.disabled = copy.disabled = !n;
    try { localStorage.setItem(data.draft, JSON.stringify(all)); } catch { /* private window: drafts just aren't kept */ }
  }
  try {
    (JSON.parse(localStorage.getItem(data.draft)) ?? []).forEach((a, i) => {
      const c = cards[i]; if (!c) return;
      c.querySelectorAll('input').forEach(x => x.checked = x.value === a.verdict || a.reasons.includes(x.value));
      c.querySelector('[data-words]').value = a.words;
      if (a.skipped) skip(c, true);
    });
  } catch { /* nothing kept */ }

  function skip(c, on) { c.classList.toggle('skipped', on); c.querySelector('.skip').textContent = on ? 'Skipped. Answer it after all' : 'Skip this one'; }
  cards.forEach(c => c.querySelector('.skip').addEventListener('click', () => { skip(c, !c.classList.contains('skipped')); update(); }));
  document.addEventListener('input', update);

  save.addEventListener('click', () => {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([file()], { type: 'application/json' }));
    a.download = data.file; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000);
    count.textContent = `Saved as ${data.file}. The next comparison reads this file.`;
  });
  copy.addEventListener('click', async () => {
    try { await navigator.clipboard.writeText(file()); count.textContent = 'Answers copied. Paste them back to Claude.'; }
    catch { text.value = file(); handover.hidden = false; text.focus(); text.select(); count.textContent = 'Select and copy the text below.'; }
  });
  update();
})();
