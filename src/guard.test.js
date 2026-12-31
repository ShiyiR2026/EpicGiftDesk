'use strict';
// Run with Node. Fixtures are in memory only. No browser, account or network.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, 'guard.js'), 'utf8');
const region=fs.readFileSync(path.join(__dirname,'region.js'),'utf8');
const launcher=fs.readFileSync(path.join(__dirname,'launcher.js'),'utf8');
const guard = new vm.Script('(' + source + ')(job,'+region+','+launcher+')');
const title = "Another Crab's Treasure";
const url = 'https://store.epicgames.com/purchase?offers=1-namespace-offer123';
class Element {
  constructor(tag, content = '', attrs = {}) {
    this.tag = tag;
    this.attrs = attrs;
    this.content = content;
    this.children = [];
    this.isConnected = true;
    this.clicks = 0;
  }
  append(...children) {
    children.forEach(e => { e.parentElement = this; this.children.push(e); });
    return this;
  }
  get innerText() {
    if (this.hidden) return '';
    return [this.content, ...this.children.map(c => c.innerText)].filter(Boolean).join('\n');
  }
  getAttribute(k) { return this.attrs[k] || null; }
  hasAttribute(k) { return Object.prototype.hasOwnProperty.call(this.attrs,k); }
  getClientRects() { return this.hidden ? [] : [{}]; }
  checkVisibility() { return !this.hidden && (!this.parentElement || this.parentElement.checkVisibility()); }
  click() { this.clicks++; }
  contains(e) { return e === this || this.children.some(child => child.contains(e)); }
  closest(s) { return this.matches(s) ? this : this.parentElement?.closest(s); }
  matches(s) {
    if (s === '*') return true;
    if (s === ':disabled') return !!this.disabled;
    if (s.startsWith('.')) return (this.attrs.class || '').split(' ').includes(s.slice(1));
    if (s.startsWith('#')) return this.attrs.id === s.slice(1);
    const m = s.match(/^(\w*)\[([\w-]+)([\^*]?=)"([^"]*)"\]$/);
    if (!m) return s === this.tag;
    if (m[1] && this.tag !== m[1]) return false;
    const val = this.attrs[m[2]] || '';
    return m[3] === '=' ? val === m[4] : m[3] === '*=' ? val.includes(m[4]) : val.startsWith(m[4]);
  }
  querySelectorAll(s) {
    return this.children.flatMap(e => [
      ...(s.split(',').some(sel => e.matches(sel)) ? [e] : []), ...e.querySelectorAll(s)
    ]);
  }
  querySelector(s) { return this.querySelectorAll(s)[0] || null; }
}
const el = (tag, content, cls) => new Element(tag, content, {class:cls});
const row = (label, price) => el('div', '', 'payment-price').append(
  el('span', label, 'payment-price__label'), el('span', price, 'payment-price__value'));
function page() {
  const item = el('div', '', 'payment-offer').append(el('h3', title, 'payment-offer__title'), el('del', '$29.99'));
  const total = row('Total', '$0.00');
  const button = el('button', 'Place Order', 'payment-order-confirm__btn');
  const root = new Element('main', '', {id:'purchase-app'}).append(
    item, row('Subtotal', '$29.99'), row('Discount', '-$29.99'), total, button);
  const document = new Element('html').append(root);
  document.body = root;
  const job = {titles:[title], endMs:Date.now() + 10000, click:true};
  const location = {href:url};
  const context = vm.createContext({document, location, job, URL,getComputedStyle:()=>({visibility:'visible'})});
  return {item, total, button, root, document, job, location, run:() => guard.runInContext(context)};
}
let count = 0;
function check(name, expected, setup) {
  const p = page();
  setup(p);
  assert.equal(p.run(), expected, name);
  assert.equal(p.button.clicks, expected === 'SENT' ? 1 : 0, name + ' clicks');
  if (expected === 'SENT') {
    assert.equal(p.run(), 'WAIT', name + ' repeated');
    assert.equal(p.button.clicks, 1, name + ' duplicate click');
    p.root.append(el('h1', 'Thanks for your order!'));
    assert.equal(p.run(), 'THANKS', name + ' receipt');
  }
  count++;
}
check('preview', 'READY', p => p.job.click = false);
check('exact zero', 'SENT', () => {});
check('region-only error before checkout','REGION',p=>{
  p.job.click=false;p.root.children=[];p.root.append(el('h1','当前地区该内容不可用'));
});
check('region and visible order conflict','UNSAFE',p=>{
  p.job.click=false;p.root.append(el('h1','当前地区该内容不可用'));
});
check('region changes after preview','UNSAFE',p=>{
  p.root.children=[];p.root.append(el('h1','当前地区该内容不可用'));
});
check('region never overrides submitted state','WAIT',p=>{
  p.job.click=false;p.document[Symbol.for('epic.freegames.order.sent')]=true;
  p.root.children=[];p.root.append(el('h1','当前地区该内容不可用'));
});
const index = JSON.parse(fs.readFileSync(path.join(__dirname, 'catalog-20261231.json'), 'utf8'));
const ep1 = index.find(g=>g.Slug==='3-out-of-10-ep-1').Title;
const ep2 = index.find(g=>g.Slug==='3-out-of-10-ep-2').Title;
for(const name of [ep1,ep2]){
  check('episode punctuation and zero '+name,'SENT',p=>{
    p.job.titles=[name];p.item.children[0].content=name.replace('"','“').replace('"','”');
  });
  check('wrong episode '+name,'UNSAFE',p=>{
    p.job.titles=[name];p.item.children[0].content=name===ep1?ep2:ep1;
  });
  check('season bundle '+name,'UNSAFE',p=>{
    p.job.titles=[name];p.item.children[0].content='3 out of 10: Season One';
  });
}
check('checkout hidden', 'WAIT_ORDER_BUTTON',p=>{p.job.diagnose=true;p.button.hidden=true;});
check('checkout button disabled', 'WAIT_ORDER_DISABLED',p=>{p.job.diagnose=true;p.button.disabled=true;});
check('Chinese typography for same game', 'SENT', p => {
  p.job.titles=["Another Crab's Treasure"];p.item.children[0].content='《Another Crab’s Treasure™》';
});
check('Different edition in quotes', 'UNSAFE', p => {
  p.job.titles=["Another Crab's Treasure"];p.item.children[0].content='《Another Crab’s Treasure Deluxe》';
});
check('gift as a game title', 'SENT', p => {
  p.item.children[0].content = p.job.titles[0] = 'The Gift';
});
check('formatted game title', 'SENT', p => p.item.children[0].content = 'ANOTHER CRAB’S TREASURE');
check('nested price section', 'SENT', p => {
  const rows = p.root.children.splice(1, 3);
  p.total.attrs.class = 'payment-price__row';
  p.root.append(el('div', '', 'payment-price').append(...rows));
});
check('percentage with zero total', 'SENT', p => {
  p.root.children[2].children[1].content = '-100%';
  p.total.children[0].content = '总额';
  p.total.children[1].content = '¥0.00';
});
check('single inline total', 'SENT', p => {
  p.total.children = [];
  p.total.content = '总额：¥0.00';
});
check('Chinese UI', 'SENT', p => {
  p.button.content = '下单';
  p.total.children[0].content = '总计：';
  p.total.children[1].content = '￥ 0.00';
  p.location.href = 'https://www.epicgames.com/store/zh-CN/purchase';
});
check('marketing opt-out', 'SENT', p => p.root.append(
  el('label', 'I would like to receive marketing emails').append(new Element('input', '', {type:'checkbox'}))));
check('unclassified product with an offer tuple', 'SENT', p => {
  p.item.attrs.class = '';
  p.item.children[0].attrs.class = '';
});
for (const val of ['¥0', 'HK$0.00', 'NZ$0.00', '0.00元', '0,00 €', '人民币 0.00', '免费', 'Free', 'USD $0.00', 'CN¥0.00'])
  check('zero ' + val, 'SENT', p => p.total.children[1].content = val);
for (const val of ['$0.01', '¥100', '$1.00', '1,00 €', 'USD 20.00', '$0.00 or $10.00', 'Free trial', '0.0.0', '-0.00', '—', '', '$0.00 EUR', '0%'])
  check('reject ' + val, 'UNSAFE', p => p.total.children[1].content = val);
for (const href of ['http://store.epicgames.com/purchase', url.replace('.com/', '.com.attacker.test/'),
  'https://store.epicgames.com/purchase/other', 'https://store.epicgames.com:444/purchase',
  'https://store.epicgames.com/p/game', 'https://example.test/purchase'])
  check('wrong origin or page ' + href, 'WAIT', p => p.location.href = href);
for (const extra of ['&offers=1-other-game', ',1-other-game', '&isGift=true', '&fromCart=true',
  '&isGift=0&isGift=1','&fromCart=false&fromCart=true','&FROMCART=true','&isSubscription=1',
  '&purchaseAsGift=true','&offers%5B%5D=1-other-game','&Offers=1-other-game'])
  check('extra item or gift ' + extra, 'UNSAFE', p => p.location.href += extra);
check('quantity', 'UNSAFE', p => p.location.href = url.replace('=1-', '=2-'));
check('title mismatch', 'UNSAFE', p => p.job.titles = ['Crab']);
check('title missing', 'UNSAFE', p => p.item.children[0].content = '');
check('another item', 'UNSAFE', p => p.root.append(el('div', 'Other', 'payment-offer')));
check('unknown cart', 'UNSAFE', p => {
  p.item.attrs.class = ''; p.item.children[0].attrs.class = '';
  p.location.href = url.split('?')[0];
});
check('subtotal only', 'UNSAFE', p => p.total.children[0].content = 'Subtotal');
check('two totals', 'UNSAFE', p => p.root.append(row('Total', '$12')));
check('second inline total', 'UNSAFE', p => p.root.append(el('span', 'Total: $10.00')));
check('inline and conflicting value', 'UNSAFE', p => {
  p.total.children[0].content = 'Total: $0.00';
  p.total.children[1].content = '$10.00';
});
check('two zero totals', 'UNSAFE', p => p.root.append(row('Total', '$0')));
check('extra price', 'UNSAFE', p => p.total.append(el('span', '$12')));
check('duplicate button', 'UNSAFE', p => p.root.append(el('button', '下单')));
check('expired', 'UNSAFE', p => p.job.endMs = Date.now() - 1);
check('ambiguous deadline', 'UNSAFE', p => p.job.endMs = null);
check('disabled', 'WAIT', p => p.button.disabled = true);
check('hidden', 'WAIT', p => p.button.hidden = true);
check('not order button', 'WAIT', p => p.button.content = 'Pay now');
check('human check', 'VERIFY', p => p.root.append(new Element('iframe', '', {src:'https://hcaptcha.com/check'})));
check('consent', 'VERIFY', p => p.root.append(
  el('label', 'I agree to the terms').append(new Element('input', '', {type:'checkbox'}))));
check('age gate', 'VERIFY', p => p.root.append(el('p', 'Verify your age')));
for (const t of ['Wallet balance', 'Credit card', 'Epic Rewards applied', 'Gift', 'Annual subscription', '数量: 2', '自动续费',
  'Billed monthly','Renews automatically','Next charge $5.00','Free now, $2.99 per month','Pay later',
  '先享后付','每月扣款 10 元','下次付款','試用','自動續費'])
  check(t, 'UNSAFE', p => p.root.append(el('p', t)));
check('false cart flags are not purchases from cart','SENT',p=>p.location.href+='&fromCart=false&isGift=0');
check('read-only cannot enter checkout','UNSAFE',p=>p.job.review=true);
check('link styled as order','UNSAFE',p=>p.button.tag='a');
check('download attribute','UNSAFE',p=>p.button.attrs.download='');
check('form target','UNSAFE',p=>p.button.attrs.formaction='/download');
check('missing ticket on new document','UNSAFE',p=>p.job.ticket='batch');
for (const [key,modify] of [
  ['unchanged',()=>{}],
  ['another offer',p=>p.location.href=url.replace('offer123','other')],
  ['same title but new navigation',p=>p.location.href=url+'&reload=1'],
  ['another batch',p=>p.job.ticket='another'],
  ['changed order button',p=>{p.root.children.pop();p.root.append(el('button','Place Order'));}],
  ['changed price',p=>p.total.children[1].content='$5'],
  ['new subscription',p=>p.root.append(el('p','Billed annually'))],
  ['deadline elapsed',p=>p.job.endMs=0],
  ['missing second check',()=>{}]
]) {
  const p=page();
  Object.assign(p.job,{click:false,ticket:'queue'});
  assert.equal(p.run(),'READY');
  p.job.repeat=true;
  if(key!=='missing second check')assert.equal(p.run(),'READY');
  modify(p);
  p.job.click=true;
  assert.equal(p.run(),key==='unchanged'?'SENT':'UNSAFE',key);
  assert.equal(p.button.clicks,key==='unchanged'?1:0,key);
  count++;
}
console.log('Checkout guard: ' + count + ' cases passed');
