'use strict';
// Offline fixtures. Any attempt to activate a button or a link fails the test.
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const code = fs.readFileSync(__dirname + '/launcher.js', 'utf8');
class Element {
    constructor(tag, content = '', attrs = {}) {
        this.tagName = tag.toUpperCase();
        this.attrs = attrs;
        this.content = content;
        this.children = [];
        this.isConnected = true;
        this.href = attrs.href || '';
    }
    append(...nodes) {
        for (const n of nodes) { n.parentElement = this; this.children.push(n); }
        return this;
    }
    get innerText() {
        return this.checkVisibility() ?
            [this.content, ...this.children.map(n => n.innerText)].filter(Boolean).join('\n') : '';
    }
    get textContent() { return [this.content, ...this.children.map(n=>n.textContent)].join(' '); }
    checkVisibility() { return !this.hidden && (!this.parentElement || this.parentElement.checkVisibility()); }
    getClientRects() { return this.checkVisibility() ? [{}] : []; }
    getBoundingClientRect() { return {x:0, y:0, width:420, height:240}; }
    getAttribute(k) { return this.attrs[k] ?? null; }
    hasAttribute(k) { return Object.hasOwn(this.attrs,k); }
    contains(n) { return n === this || this.children.some(c => c.contains(n)); }
    matches(s) {
        return s.split(',').some(part => {
            const sel = part.trim();
            if (sel === '*') return true;
            if (sel.startsWith('#')) return this.attrs.id === sel.slice(1);
            if (sel.startsWith('.')) return (this.attrs.class || '').split(/\s+/).includes(sel.slice(1));
            const m = sel.match(/^([\w-]*)\[([\w-]+)(?:([*^$]?=)["']?([^"'\]]*)["']?)?\]$/);
            if (!m) return sel.toUpperCase() === this.tagName;
            if ((m[1] && m[1].toUpperCase() !== this.tagName) || !this.hasAttribute(m[2])) return false;
            const v = this.attrs[m[2]];
            return !m[3] || (m[3]==='*=' ? v.includes(m[4]) : m[3]==='^=' ? v.startsWith(m[4]) :
                m[3]==='$=' ? v.endsWith(m[4]) : v===m[4]);
        });
    }
    closest(s) { return this.matches(s) ? this : this.parentElement?.closest(s) || null; }
    querySelectorAll(s) {
        return this.children.flatMap(c => [...(c.matches(s) ? [c] : []), ...c.querySelectorAll(s)]);
    }
    querySelector(s) { return this.querySelectorAll(s)[0] || null; }
    click() { throw new Error('Launcher probe must be read-only'); }
}
const el = (tag, content, attrs) => new Element(tag, content, attrs);
const questions = [
    ['Got Epic Games?', 'Yes, I have Epic Games', 'No, I need Epic Games'],
    ['Do you have the Epic Games Launcher installed?', 'Yes, I have the Epic Games Launcher', 'No, download the Epic Games Launcher'],
    ['您是否已安装 Epic 游戏启动器？', '我已安装 Epic 游戏启动器', '下载 Epic 游戏启动器']
];
function prompt([heading,yes,no],links=false) {
    const open=links ? el('a',yes,{href:'com.epicgames.launcher://store'}) : el('button',yes);
    const download=links ? el('a',no,{href:'https://store.epicgames.com/download',download:''}) : el('button',no);
    return el('div','',{role:'dialog','aria-modal':'true'}).append(el('h2',heading),open,download);
}
let count=0;
function check(kind,label,expected,...nodes) {
    const root=el('main','',kind==='checkout' ? {id:'purchase-app'} : {}).append(...nodes);
    const body=el('body').append(root);
    const document=el('html').append(body);
    document.body=body;
    document.readyState='complete';
    const window={};
    window.top=window;
    const location=new URL('https://store.epicgames.com/'+(kind==='checkout'?'purchase':'p/example'));
    const context={window,document,location,URL,getComputedStyle:n=>({
        visibility:n.checkVisibility()?'visible':'hidden',display:'block',opacity:'1',position:'static'
    })};
    const fn=vm.runInNewContext(code,context);
    const result=fn(kind);
    assert.notEqual(result,'OWNED',label+' must not establish ownership');
    if(expected===null)assert.notEqual(result,'LAUNCHER',label);
    else assert.equal(result,expected,label);
    count++;
}
for(const kind of ['product','checkout']){
    for(const q of questions){
        check(kind,kind+' '+q[0],'LAUNCHER',prompt(q));
        check(kind,kind+' anchors '+q[0],'LAUNCHER',prompt(q,true));
    }
    check(kind,'ordinary page','',el('h1','Puzzle game'),el('p','Free'));
    check(kind,'permanent header link','',el('header').append(el('a','Download Epic Games',{href:'https://store.epicgames.com/download'})));
    check(kind,'description only','',el('section','This game requires the Epic Games Launcher to be installed.',{'data-testid':'product-description'}));
    const hidden=prompt(questions[2]);hidden.hidden=true;
    check(kind,'hidden prompt','',hidden);
    check(kind,'age check',null,prompt(questions[2]).append(el('p','请输入您的出生日期')));
    check(kind,'captcha',null,prompt(questions[1]).append(el('iframe','',{src:'https://test.invalid/captcha',title:'captcha challenge'})));
    check(kind,'sign-in',null,prompt(questions[1]).append(el('p','Please sign in'),el('input','',{type:'password'})));
    check(kind,'agreement',null,prompt(questions[2]).append(el('div','请阅读并同意用户许可协议',{'data-testid':'eula'})));
    check(kind,'order still active',null,prompt(questions[0]),el('button','Place Order',{class:'payment-order-confirm__btn'}));
}
console.log('Launcher prompt checks: '+count+' passed');
