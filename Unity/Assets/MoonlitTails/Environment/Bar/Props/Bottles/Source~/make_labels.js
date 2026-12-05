// Builds BottleAtlas.png: one paper label per bottle, plus the colour strips the bottle meshes are painted from.
// Run from this folder:  node make_labels.js
// Needs Microsoft Edge (or set EDGE to a Chrome/Edge executable). Writes labels.html here and ../BottleAtlas.png.
// The cell layout must match BottleMaker.cs (Tools > Moonlit Tails > Art > Rebuild Bottles), which maps the UVs.
const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');

const here = __dirname;
const spec = JSON.parse(fs.readFileSync(path.join(here, 'bottles.json'), 'utf8'));
const S = 2048, CELL_W = 512, CELL_H = 384, COLS = 4, PAD = 6;
const STRIP_TOP = 1536, STRIP_BOTTOM = 1856, STRIP_MARGIN = 8, CAP_TOP = 1856, ACCENT_TOP = 1952, SWATCH_W = 128;

// Same maths as BottleMaker.LabelRect: the label keeps its real width:height and fits inside its cell.
function labelRect(i, w, h) {
  const x0 = (i % COLS) * CELL_W + PAD, y0 = Math.floor(i / COLS) * CELL_H + PAD;
  const bw = CELL_W - 2 * PAD, bh = CELL_H - 2 * PAD, a = w / h;
  let fw, fh;
  if (a >= bw / bh) { fw = bw; fh = bw / a; } else { fh = bh; fw = bh * a; }
  return { x: x0 + (bw - fw) / 2, y: y0 + (bh - fh) / 2, w: fw, h: fh };
}

// Small motifs, drawn in a 100 x 100 box.
const icon = {
  moon: c => `<svg viewBox="0 0 100 100"><path d="M62 8a42 42 0 1 0 30 62A34 34 0 1 1 62 8z" fill="${c}"/></svg>`,
  stars: c => `<svg viewBox="0 0 300 100"><g fill="${c}">${[50, 150, 250].map(x => `<path d="M${x} 14l10 26 28 2-22 17 8 27-24-15-24 15 8-27-22-17 28-2z"/>`).join('')}</g></svg>`,
  agave: c => `<svg viewBox="0 0 100 100"><g fill="${c}"><path d="M50 95L44 30 50 4 56 30z"/><path d="M50 95L22 40 8 22 34 38z"/><path d="M50 95L78 40 92 22 66 38z"/><path d="M50 95L10 68 0 58 22 60z"/><path d="M50 95L90 68 100 58 78 60z"/></g></svg>`,
  bubbles: c => `<svg viewBox="0 0 100 100"><g fill="none" stroke="${c}" stroke-width="6"><circle cx="30" cy="66" r="18"/><circle cx="66" cy="38" r="13"/><circle cx="72" cy="78" r="8"/><circle cx="38" cy="22" r="7"/></g></svg>`,
  orange: c => `<svg viewBox="0 0 100 100"><circle cx="50" cy="50" r="46" fill="${c}"/><circle cx="50" cy="50" r="38" fill="#FFD9A0"/><g stroke="${c}" stroke-width="4">${[0, 45, 90, 135].map(a => `<line x1="50" y1="12" x2="50" y2="88" transform="rotate(${a} 50 50)"/>`).join('')}</g></svg>`,
  bean: c => `<svg viewBox="0 0 100 100"><ellipse cx="50" cy="50" rx="30" ry="44" fill="${c}" transform="rotate(30 50 50)"/><path d="M36 14C64 36 36 64 64 86" stroke="#C49A6C" stroke-width="6" fill="none" transform="rotate(30 50 50)"/></svg>`,
  leaf: c => `<svg viewBox="0 0 100 100"><path d="M50 96C20 70 18 30 50 4c32 26 30 66 0 92z" fill="${c}"/><path d="M50 92V14M50 40l-14-10M50 56l14-10M50 72l-14-10" stroke="#1E2B24" stroke-width="5"/></svg>`,
  drop: c => `<svg viewBox="0 0 100 100"><path d="M50 4C34 34 20 50 20 66a30 30 0 0 0 60 0C80 50 66 34 50 4z" fill="${c}"/><ellipse cx="38" cy="66" rx="7" ry="12" fill="#fff" opacity=".7"/></svg>`,
  drips: c => `<svg viewBox="0 0 400 60" preserveAspectRatio="none"><path d="M0 0H400V22C380 22 378 54 362 54S346 24 330 22 300 40 284 40 268 22 250 22 230 58 212 58 194 24 176 22 150 36 134 36 118 22 100 22 80 50 62 50 46 22 28 22 10 34 0 30z" fill="${c}"/></svg>`,
  pomegranate: c => `<svg viewBox="0 0 100 100"><circle cx="50" cy="58" r="38" fill="${c}"/><path d="M38 22l4-16 8 10 8-10 4 16z" fill="${c}"/><g fill="#FFC2CC">${[[38, 52], [56, 48], [46, 66], [64, 64], [32, 70], [54, 80]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r="5"/>`).join('')}</g></svg>`,
  lime: c => `<svg viewBox="0 0 100 100"><circle cx="50" cy="50" r="46" fill="${c}"/><circle cx="50" cy="50" r="38" fill="#E6F5B0"/><g fill="#B5DA5A">${[0, 60, 120, 180, 240, 300].map(a => `<path d="M50 50L46 16h8z" transform="rotate(${a} 50 50)"/>`).join('')}</g><circle cx="50" cy="50" r="6" fill="#E6F5B0"/></svg>`,
  apple: c => `<svg viewBox="0 0 100 100"><path d="M50 30C30 16 8 28 10 56c2 26 20 42 32 40 4-1 6-3 8-3s4 2 8 3c12 2 30-14 32-40C92 28 70 16 50 30z" fill="${c}"/><path d="M50 30C50 18 54 10 60 4" stroke="#5A3A1A" stroke-width="5" fill="none"/><path d="M56 16c10-10 22-8 26-4-8 8-18 8-26 4z" fill="#4C8A2E"/></svg>`,
  flask: c => `<svg viewBox="0 0 100 100"><path d="M38 6h24v6h-4v26l28 46c4 8 0 12-8 12H20c-8 0-12-4-8-12l28-46V12h-4z" fill="none" stroke="${c}" stroke-width="6"/><path d="M24 70h52l8 14c2 4 0 6-4 6H20c-4 0-6-2-4-6z" fill="${c}"/></svg>`,
  lemon: c => `<svg viewBox="0 0 100 100"><ellipse cx="50" cy="52" rx="40" ry="30" fill="${c}" transform="rotate(-25 50 52)"/><path d="M14 70l-8 6M86 34l8-6" stroke="${c}" stroke-width="8" stroke-linecap="round"/><ellipse cx="40" cy="46" rx="12" ry="6" fill="#fff" opacity=".5" transform="rotate(-25 40 46)"/></svg>`,
  barrel: c => `<svg viewBox="0 0 100 100"><path d="M22 10h56c10 24 10 56 0 80H22c-10-24-10-56 0-80z" fill="${c}"/><g stroke="#3A1A08" stroke-width="5"><line x1="16" y1="30" x2="84" y2="30"/><line x1="16" y1="70" x2="84" y2="70"/></g></svg>`,
};

// One template per bottle style. Each returns the label's inner HTML and its own CSS class does the look.
const styles = {
  whiskey: b => `<div class="fam">${b.family}</div><div class="ic" style="height:16%">${icon.moon('#B8913A')}</div><div class="name" data-max="110">${b.name}</div>`,
  bourbon: b => `<div class="ic" style="height:11%;width:46%">${icon.stars('#E9C46A')}</div><div class="name" data-max="124">${b.name}</div><div class="fam">${b.family} · No. 2</div>`,
  tequila: b => `<div class="ic" style="height:22%">${icon.agave('#F6E7B0')}</div><div class="name" data-max="124">${b.name}</div><div class="fam">${b.family}</div>`,
  tonic: b => `<div class="ic" style="height:14%">${icon.bubbles('#2B6CB0')}</div><div class="name" data-max="110">${b.name}</div><div class="fam">${b.family}</div><div class="wave"></div>`,
  orange: b => `<div class="band"></div><div class="fam">${b.family}</div><div class="ic" style="height:20%">${icon.orange('#F07D1E')}</div><div class="name" data-max="76">${b.name}</div><div class="band"></div>`,
  espresso: b => `<div class="ic" style="height:22%">${icon.bean('#3A2216')}</div><div class="name" data-max="116">${b.name}</div><div class="fam">${b.family}</div>`,
  tea: b => `<div class="fam">${b.family}</div><div class="ic" style="height:20%">${icon.leaf('#C9A24A')}</div><div class="name" data-max="76">${b.name}</div>`,
  syrup: b => `<div class="ic" style="height:20%">${icon.drop('#E77FA0')}</div><div class="name" data-max="130">${b.name}</div><div class="fam">${b.family}</div>`,
  cola: b => `<div class="name" data-max="150">${b.name}</div>`,
  caramel: b => `<div class="drips">${icon.drips('#5A2A0C')}</div><div class="name" data-max="104">${b.name}</div><div class="fam">${b.family}</div>`,
  grenadine: b => `<div class="ic" style="height:24%">${icon.pomegranate('#A0102A')}</div><div class="name" data-max="70">${b.name}</div><div class="fam">${b.family}</div>`,
  lime: b => `<div class="ic" style="height:24%">${icon.lime('#3E8E2E')}</div><div class="name" data-max="116">${b.name}</div><div class="fam">${b.family}</div>`,
  cider: b => `<div class="ic" style="height:20%">${icon.apple('#B5262A')}</div><div class="name" data-max="100">${b.name}</div><div class="fam">${b.family}</div>`,
  grapefruit: b => `<div class="head">${b.family} · No. 32</div><div class="ic" style="height:20%">${icon.flask('#C83C5A')}</div><div class="name" data-max="84">${b.name}</div>`,
  sourmix: b => `<div class="ic" style="height:22%">${icon.lemon('#E3C21A')}</div><div class="name" data-max="88">${b.name}</div><div class="fam">${b.family}</div>`,
};

const css = `
html,body{margin:0;width:${S}px;height:${S}px;background:transparent;overflow:hidden}
.label{position:absolute;box-sizing:border-box;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:2%;text-align:center;overflow:hidden}
.ic{width:60%;display:flex;justify-content:center}.ic svg{height:100%;width:auto}
.name{width:92%;font-weight:700;line-height:.95;overflow-wrap:normal}
.fam{font:600 24px Bahnschrift,'Segoe UI',sans-serif;letter-spacing:5px;text-transform:uppercase}
.narrow .fam{font-size:20px;letter-spacing:3px}
.whiskey{background:#F3E6C8;border:10px double #B8913A;outline:3px solid #6B4A1A;outline-offset:-22px}.whiskey .name{font-family:Georgia,serif;color:#2A1A08}.whiskey .fam{color:#8A6420}
.bourbon{background:#141010;border:8px solid #E9C46A;border-radius:50%/42%}.bourbon .name{font-family:Georgia,serif;font-style:italic;color:#E9C46A}.bourbon .fam{color:#E9C46A}
.tequila{background:#2E8C86;clip-path:polygon(0 0,100% 0,92% 50%,100% 100%,0 100%,8% 50%)}.tequila .name{width:72%;font-family:Bahnschrift,sans-serif;text-transform:uppercase;color:#FFF8E0;letter-spacing:3px}.tequila .fam{color:#F6E7B0}
.tonic{background:#FFFFFF;border:6px solid #2B6CB0;border-radius:36px}.tonic .fam{margin-bottom:10%}.tonic .name{font-family:'Trebuchet MS',sans-serif;color:#1F5FA8}.tonic .fam{color:#2B6CB0}
.tonic .wave{position:absolute;left:0;right:0;bottom:0;height:8%;background:repeating-radial-gradient(circle at 50% 0,#2B6CB0 0 10px,#fff 10px 20px)}
.orange{background:#FBF1DC;border:4px solid #8A4A14;justify-content:space-between;padding:0 0 0 0}.orange .band{width:100%;height:7%;background:#F07D1E}.orange .name{font-family:Georgia,serif;color:#6A2E06}.orange .fam{color:#B5531B}
.espresso{background:#C49A6C;border:8px solid #3A2216;border-radius:22px}.espresso .name{font-family:Constantia,Georgia,serif;color:#2A140A}.espresso .fam{color:#3A2216}
.tea{background:#1E2B24;border:6px solid #C9A24A;outline:2px solid #C9A24A;outline-offset:-16px}.tea .name{font-family:'Palatino Linotype',Georgia,serif;color:#E9C46A}.tea .fam{color:#C9A24A}
.syrup{background:#FCE3EC;border:8px solid #E77FA0;border-radius:50%}.syrup .name{font-family:Georgia,serif;font-style:italic;color:#A3264F}.syrup .fam{color:#C2416E}
.cola{background:#C8202B;border-top:8px solid #fff;border-bottom:8px solid #fff;flex-direction:row;gap:5%}.cola .name{width:auto;font-family:Georgia,serif;font-style:italic;color:#fff}.cola .taste{flex-direction:column}
.caramel{background:#E9C38A;border:6px solid #5A2A0C;border-radius:14px;padding-top:9%}.caramel .drips{position:absolute;left:0;right:0;top:0;height:14%}.caramel .drips svg{width:100%;height:100%}.caramel .name{font-family:Constantia,Georgia,serif;color:#4A230A}.caramel .fam{color:#5A2A0C}
.grenadine{background:#F7E8EA;border:8px solid #A0102A;border-radius:50% 50% 14px 14px/26% 26% 14px 14px}.grenadine .name{font-family:Georgia,serif;color:#7A0A1E}.grenadine .fam{color:#A0102A}
.lime{background:#8CC63F;border:6px solid #2F6E22;border-radius:30px}.lime .name{font-family:'Trebuchet MS',sans-serif;color:#fff;-webkit-text-stroke:2px #1F4A16}.lime .fam{color:#1F4A16}
.cider{background:#FBF3E2;border:8px solid #B5262A;clip-path:polygon(0 0,100% 0,100% 72%,50% 100%,0 72%);justify-content:center}.cider .fam{margin-bottom:24%}.cider .name{width:84%;font-family:Georgia,serif;color:#8A1A1E}.cider .fam{color:#B5262A}
.grapefruit{background:#FFFFFF;border:5px solid #C83C5A;justify-content:flex-start}.grapefruit .head{width:100%;background:#F2788A;color:#fff;font:700 24px Bahnschrift,sans-serif;letter-spacing:3px;text-transform:uppercase;padding:6px 0;margin-bottom:4%}.grapefruit .name{font-family:Bahnschrift,sans-serif;color:#3A0A14}
.sourmix{background:#F2E35A;border:10px dashed #3F7F2A;border-radius:18px}.sourmix .name{font-family:'Segoe UI Black','Segoe UI',sans-serif;color:#2A4A12}.sourmix .fam{color:#3F7F2A}
`;

let body = '';
spec.bottles.forEach((b, i) => {
  const r = labelRect(i, b.label.w, b.label.h);
  body += `<div class="label ${b.style}${r.w < 300 ? " narrow" : ""}" style="left:${r.x}px;top:${r.y}px;width:${r.w}px;height:${r.h}px">${styles[b.style](b)}</div>\n`;
  // the glass strip: liquid up to the fill line, glass above it; alpha is how glossy (smoothness)
  const x = i * SWATCH_W, span = STRIP_BOTTOM - STRIP_TOP - 2 * STRIP_MARGIN;
  const line = STRIP_BOTTOM - STRIP_MARGIN - b.fill * span;
  body += `<div style="position:absolute;left:${x}px;top:${STRIP_TOP}px;width:${SWATCH_W}px;height:${line - STRIP_TOP}px;background:${b.glass};opacity:.92"></div>`;
  body += `<div style="position:absolute;left:${x}px;top:${line}px;width:${SWATCH_W}px;height:${STRIP_BOTTOM - line}px;background:${b.liquid};opacity:.92"></div>`;
  body += `<div style="position:absolute;left:${x}px;top:${CAP_TOP}px;width:${SWATCH_W}px;height:${ACCENT_TOP - CAP_TOP}px;background:${b.cap};opacity:${b.capGloss}"></div>`;
  body += `<div style="position:absolute;left:${x}px;top:${ACCENT_TOP}px;width:${SWATCH_W}px;height:${S - ACCENT_TOP}px;background:${b.accent};opacity:${b.accentGloss}"></div>\n`;
});

// Shrinks each name until it fits its label on at most two lines.
const fit = `<script>
for (const n of document.querySelectorAll('.name')) {
  const label = n.closest('.label');
  let size = +n.dataset.max; n.style.fontSize = size + 'px';
  const tooBig = () => n.scrollWidth > n.clientWidth + 1 || label.scrollHeight > label.clientHeight + 1 || n.getClientRects().length && n.offsetHeight > size * 2.05;
  while (size > 20 && tooBig()) { size -= 2; n.style.fontSize = size + 'px'; }
}
</script>`;

const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><style>${css}</style></head><body>${body}${fit}</body></html>`;
const htmlPath = path.join(here, 'labels.html');
fs.writeFileSync(htmlPath, html);

const out = path.resolve(here, '..', 'BottleAtlas.png');
const edge = process.env.EDGE || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const profile = fs.mkdtempSync(path.join(require('os').tmpdir(), 'moonlit-labels-'));   // its own profile, so an open Edge window can't swallow the run
execFileSync(edge, ['--headless', '--user-data-dir=' + profile, '--no-first-run', '--disable-gpu', '--hide-scrollbars', '--default-background-color=00000000',
  '--force-device-scale-factor=1', `--window-size=${S},${S}`, `--screenshot=${out}`, 'file:///' + htmlPath.replace(/\\/g, '/')], { stdio: ['ignore', 'ignore', 'inherit'], timeout: 90000 });
fs.rmSync(profile, { recursive: true, force: true });
console.log('wrote', out);
