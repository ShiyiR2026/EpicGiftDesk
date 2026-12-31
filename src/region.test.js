'use strict';
// Text-only fixtures: one visible h1, no browser, account, or network.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const script = new vm.Script(fs.readFileSync(path.join(__dirname, 'region.js'), 'utf8'));
const blocked = [
    '当前地区该内容不可用',
    '内容品当前在您所在平台或地区不可用',
    '该内容在当前您所在平台或地区不可用',
    '该产品在您所在地区不可用',
    'This content is currently unavailable in your platform or region',
    'this game is not available in your country',
    '此內容目前在您所在的平台或地區無法使用'
];
const other = [
    '该内容不可用',
    '当前地区该内容可能不可用',
    '该产品在您所在地区可用',
    '当前地区',
    '基础游戏',
    '请先登录',
    '请输入您的出生日期',
    '请求过于频繁',
    'This content is currently unavailable',
    'This game is not unavailable in your country',
    'This game may not be available in your country',
    'This game is available in your country',
    'Select your country or region',
    'Place Order'
];
let count = 0;
function check(kind, text, expected) {
    const heading = {
        tagName: 'H1', innerText: text, textContent: text,
        getClientRects: () => [{}], checkVisibility: () => true,
        closest: () => null, getAttribute: () => null,
        querySelectorAll: () => []
    };
    const select = selector => selector.split(',').some(s => /(?:^|\s)h1$/i.test(s.trim()) || s.trim() === '*') ? [heading] : [];
    const document = {
        readyState: 'complete',
        body: {innerText: text, querySelectorAll: select},
        querySelectorAll: select
    };
    const window = {};
    window.top = window;
    const pathname = {product:'/p/example', checkout:'/purchase', redirect:'/error'}[kind];
    const location = {origin:'https://store.epicgames.com', pathname};
    location.href = location.origin + pathname;
    const regionNotice = script.runInNewContext({
        document, window, location, URL,
        getComputedStyle: () => ({visibility:'visible', display:'block', opacity:'1'})
    });
    assert.equal(regionNotice(kind), expected, kind + ' / ' + text);
    count++;
}
for (const kind of ['product', 'checkout', 'redirect']) {
    blocked.forEach(text => check(kind, text, 'REGION'));
    other.forEach(text => check(kind, text, ''));
}
console.log('Region notice checks: ' + count + ' passed');
