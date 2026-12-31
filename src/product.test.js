'use strict';
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const code = fs.readFileSync(__dirname + '/product.js', 'utf8');
const region=fs.readFileSync(__dirname+'/region.js','utf8');
const launcher=fs.readFileSync(__dirname+'/launcher.js','utf8');
let count = 0;
function test(opts, expect) {
    const {button='Get', title='Gift Game', slug='gift-game', price='Base Game\n-100%$10.00Free', dialog=false} = opts;
    const element = text => ({innerText:text, isConnected:true, getClientRects(){return [1]},querySelectorAll(){return []}});
    const headings = (opts.headings || [{text:title,main:true}]).map(h=>Object.assign(element(h.text),{
        getAttribute(name){return name==='data-testid' && h.pdp?'pdp-title':null},
        checkVisibility(){return !h.transparent},
        getClientRects(){return h.hidden?[]:[1]},
        closest(selector){
            const parts=selector.split(',').map(s=>s.trim());
            if(h.main && parts.includes('main'))return this;
            return h.inside && parts.includes(h.inside)?this:null;
        }
    }));
    let clicks=0;
    const cta = Object.assign(element(button),{parentElement:element(price), disabled:opts.disabled,
        getAttribute(name){return name==='href'?opts.href:name==='formaction'?opts.formaction:null},hasAttribute(name){return name==='download' && !!opts.download},click(){clicks++}});
    cta.parentElement.querySelectorAll = s=>s.includes('span') ? (opts.tags||[]).map(element) :
        s.includes('offer-title') && opts.localTitle ? [element(opts.localTitle)] :
        s.includes('a[href') && opts.offerHref ? [Object.assign(element('Link'),{getAttribute:()=>opts.offerHref})] : [];
    const rest = (opts.others||[]).map(t=>{
        if(typeof t==='string')t={label:t};
        const card=element(t.price||'');
        card.querySelectorAll=s=>s.includes('span')?(t.tags||[]).map(element):
            s.includes('a[href')?(t.links||[]).map(([name,url])=>Object.assign(element(name),{getAttribute:()=>url})):
            s.includes('offer-title') && t.localTitle ? [element(t.localTitle)]:[];
        const other=Object.assign(element(t.label),{parentElement:t.sibling?cta.parentElement:card,
            getAttribute(){return null},
            closest(s){return t.inside && s.split(',').includes(t.inside)?card:null},
            click(){throw Error('other offer clicked')}});
        return other;
    });
    cta.parentElement.contains = el=>opts.sameContainer && rest.includes(el);
    const win={};win.top=opts.child?{}:win;
    const context={URL,window:win,location:{origin:opts.origin||'https://store.epicgames.com',pathname:opts.path||'/p/'+slug},
        document:{body:{innerText:opts.notice},readyState:opts.loading?'loading':'complete',querySelectorAll(s) {
            if(s.includes('#global-header'))return opts.login?[Object.assign(element(opts.login[0]),{getAttribute:()=>opts.login[1]})]:[];
            if(s.includes('h1'))return opts.noTitle?[]:headings;
            if(s.includes('dialog'))return dialog?[element(typeof dialog==='string'?dialog:'Terms')]:[];
            if(s.includes('#webPurchaseContainer'))return opts.checkout?[element('Frame')]:[];
            if(s.includes('captcha'))return opts.captcha?[element('challenge')]:[];
            const extra=opts.untaggedExtra && s.includes('purchase-cta-button') ? [] : rest;
            const main=opts.untaggedMain && s.includes('purchase-cta-button') ? [] : [cta];
            return opts.noButton?[]:opts.duplicate?[cta,cta]:opts.extraFirst?[...extra,...main]:[...main,...extra];
        }},getComputedStyle(){return {visibility:opts.hidden?'hidden':'visible'}}};
    const job={titles:['Gift Game'],slug:'gift-game',click:true,endMs:Date.now()+60000,...opts.job};
    const result=vm.runInNewContext(code,context)(job,vm.runInNewContext(region,context),vm.runInNewContext(launcher,context));
    assert.equal(JSON.stringify(result),JSON.stringify(expect));
    assert.equal(clicks,expect==='GET'?1:0);
    count++;
}
test({},'GET');
test({button:'Add to Library'},'GET');
test({button:'加入游戏库'},'GET');
test({button:'加入游戏库',price:'基础游戏\n¥5'},'WAIT');
test({download:true},'CLIENT_ONLY');
for (const href of ['//example.invalid/checkout','https://store.epicgames.com@unrelated.invalid/a',
    '/%64ownload','/file.appxbundle','/%66ile.msixbundle','file:///game.msi','blob:https://store.epicgames.com/example']) {
    test({href},'CLIENT_ONLY');
    test({formaction:href},'CLIENT_ONLY');
}
test({href:'#'},'GET');
test({href:'/p/gift-game'},'GET');
for(const message of ['subscription required','free with a subscription','requires a subscription','renews automatically','需订阅','自动续费'])
    test({price:'Base Game\nFree\n'+message},'EXTRA');
for(const href of ['com.epicgames.launcher://store','epicgameslauncher://apps','https://store.epicgames.com/download','https://example.invalid/client.msi?x=1','/install/game','javascript:open()']){
    test({href},'CLIENT_ONLY');
}
for(const button of ['Download','Install','Open Launcher','Launch','下载','安装','打开启动器','立即游玩'])test({button},'CLIENT_ONLY');
test({price:'基础游戏\n免费',button:'获取'},'GET');
test({path:'/zh-CN/p/gift-game/',price:'基础游戏\n-100%¥129免费',button:'领取'},'GET');
test({path:'/en-US/p/gift-game'},'GET');
test({price:'Base Game\n$3.00'},'WAIT');
test({price:'Add-On\nFree'},'EXTRA');
test({price:'试玩版\n免费'},'EXTRA');
test({price:'Base Game\nFree\nFree Weekend'},'EXTRA');
test({price:'Base Game\nPlay for free until Sunday\nFree'},'EXTRA');
test({price:'基础游戏\n限时畅玩\n免费'},'EXTRA');
test({button:'Pre-register'},'BLOCKED');
test({button:'不可用'},'BLOCKED');
test({price:'免费'},'WAIT');
test({title:'Gift Game 2'},'MISMATCH');
test({slug:'other-slug'},'WAIT');
test({child:true},'WAIT');
test({origin:'https://store.epicgames.com.other.test'},'WAIT');
test({origin:'http://store.epicgames.com'},'WAIT');
test({dialog:true},'VERIFY');
const unavailable='当前地区该内容不可用';
test({dialog:unavailable},'REGION');
test({dialog:unavailable,notice:'请求过于频繁'},'LIMIT');
test({dialog:unavailable,notice:'请输入出生日期'},'VERIFY');
test({dialog:unavailable,captcha:true},'VERIFY');
test({dialog:unavailable,checkout:true},'CHECKOUT');
test({title:'内容品当前在您所在平台或地区不可用。'},'REGION');
test({noButton:true,noTitle:true,notice:unavailable+'\n返回商城'},'REGION');
test({noButton:true,noTitle:true,notice:unavailable,path:'/zh-CN/error',job:{click:false,noticeOnly:true}},'REGION');
test({noButton:true,noTitle:true,notice:unavailable,path:'/zh-CN/error',job:{click:true,noticeOnly:true}},'WAIT');
test({dialog:unavailable,job:{click:false,checkOnly:true}},'WAIT');
test({dialog:unavailable,slug:'other-game'},'WAIT');
test({headings:[{text:unavailable,hidden:true},{text:'Gift Game',main:true}]},'GET');
test({headings:[{text:unavailable,inside:'[data-testid="related-products"]'},{text:'Gift Game',main:true}]},'GET');
test({title:'Gift Game',notice:'This game may not be available in your country'},'GET');
test({hidden:true},'WAIT');
test({disabled:true},'WAIT');
test({noTitle:true},'WAIT');
test({duplicate:true},'WAIT');
test({button:'已拥有'},'OWNED');
test({button:'In Library'},'OWNED');
test({button:'In Library',price:'Add-On\nFree'},'EXTRA');
test({button:'已在库中',price:'原声带\n免费'},'EXTRA');
test({button:'已在库中',price:'免费'},'WAIT');
test({price:'Base Game\n$4.99\nDRM Free'},'WAIT');
test({price:'Base Game\n$4.99\nNot Free'},'WAIT');
test({price:'基础游戏\n¥36\n道具免费'},'WAIT');
test({href:'/download-launcher'},'CLIENT_ONLY');
test({href:'/app.msix'},'CLIENT_ONLY');
test({button:'立即购买'},'PAID');
test({button:'Buy Now'},'PAID');
test({button:'Add to cart'},'WAIT');
test({job:{inspect:true,slug:null}}, {slug:'gift-game',title:'Gift Game'});
test({job:{checkOnly:true}},'WAIT');
test({job:{click:false}},'READY');
test({job:{endMs:Date.now()+10000}},'EXPIRED');
test({job:{endMs:0}},'EXPIRED');
for (const endMs of [undefined,Infinity,NaN,'2099-01-01'])test({job:{endMs}},'EXPIRED');
const crab="Another Crab's Treasure";
const crabSlug="another-crabs-treasure-643c46";
const crabJob={slug:crabSlug,titles:[crab,"蟹蟹寻宝奇遇"]};
for(const name of [crab, 'Another Crab’s Treasure', 'Another Crab‘s Treasure', 'Another Crabʼs Treasure',
    'Another Crab＇s Treasure', 'Another Crab’s Treasure™', '《Another Crab’s Treasure®》', '《蟹蟹寻宝奇遇》',
    '《 蟹蟹寻宝奇遇 》™', 'Ａｎｏｔｈｅｒ Crab’s Treasure', 'Another\nCrab’s\u00a0Treasure',
    'Another Crab\u200B’s Trea\u2060sure', '蟹蟹寻宝奇遇\nAnother Crab’s Treasure']){
    test({title:name,slug:crabSlug,job:crabJob},'GET');
}
for(const name of ["Another Crabs Treasure","Another Crab's Treasure 2","Another Crab's Treasure™ Deluxe",
    crab+'\nDLC',crab+'\n特别版','《蟹蟹寻宝奇遇》 豪华版',crab+'TM','Other Game\n'+crab]) {
    test({title:name,slug:crabSlug,job:crabJob},'MISMATCH');
}
test({title:crab,slug:'wrong-game',job:crabJob},'WAIT');
test({title:crab,slug:crabSlug,job:{...crabJob,titles:[]}},'MISMATCH');
test({title:crab,slug:crabSlug,job:{...crabJob,titles:undefined}},'MISMATCH');
test({title:'《蟹蟹寻宝奇遇》',slug:crabSlug,job:crabJob,button:'已拥有'},'OWNED');
test({title:'《蟹蟹寻宝奇遇》',slug:crabSlug,job:crabJob,button:'Buy Now'},'PAID');
test({title:'Another Crab’s Treasure™',slug:crabSlug,job:crabJob,price:'Base Game\n$4.99'},'WAIT');
test({title:'Another Crab’s Treasure™',slug:crabSlug,job:crabJob,dialog:true},'VERIFY');
test({title:'Loading…'},'WAIT');
test({title:'Browse'},'WAIT');
test({loading:true},'WAIT');
test({headings:[{text:'Browse'},{text:'Gift Game',main:true}]},'GET');
test({headings:[{text:'Epic Games Store',main:true},{text:'Gift Game',main:true}]},'GET');
test({headings:[{text:'Navigation',inside:'nav'},{text:'Gift Game'}]},'GET');
test({headings:[{text:'System Requirements'},{text:'Gift Game',main:true}]},'GET');
test({headings:[{text:'System Requirements',main:true},{text:'Gift Game',pdp:true}]},'GET');
test({headings:[{text:'Other Game',pdp:true},{text:'Gift Game',main:true}]},'MISMATCH');
test({headings:[{text:'Other Game',main:true},{text:'Gift Game',main:true}]},'MISMATCH');
test({headings:[{text:'Other Game',main:true},{text:'Gift Game'}]},'MISMATCH');
test({headings:[{text:'Other Game',main:true},{text:'Gift Game',pdp:true,hidden:true}]},'MISMATCH');
test({headings:[{text:'Gift Game',transparent:true}]},'WAIT');
for(const inside of ['nav','aside','footer','li','header','[role="dialog"]','[aria-hidden="true"]','[data-testid="offer-card"]','[data-testid="related-products"]']){
    test({headings:[{text:'Gift Game',inside}]},'WAIT');
}
test({headings:[{text:'Gift Game',main:true},{text:'Other Game',main:true}],job:{inspect:true,slug:null}},'WAIT');
const index = JSON.parse(fs.readFileSync(__dirname+'/catalog-20261231.json','utf8'));
for(const number of [1,2]){
    const slug='3-out-of-10-ep-'+number;
    const title=index.find(g=>g.Slug===slug).Title;
    const episode={slug,title,job:{titles:[title],slug,diagnose:true},others:['Add to Cart','Add to Cart']};
    test({...episode,price:'Base Game\nMay include in-app purchases\nFree'},'GET');
    test({...episode,price:'Base GameMay include in-app purchases\nFree',tags:['Base Game']},'GET');
    test({...episode,price:'基础游戏可能包含应用内购买\n免费',button:'获取',tags:['基础游戏'],others:['加入购物车']},'GET');
    test({...episode,title:title.replace('"','“').replace('"','”')},'GET');
    test({...episode,button:'In Library'},'OWNED');
    test({...episode,button:'Buy Now'},'PAID');
    test({...episode,price:'Base Game\n$9.99'},'WAIT_PRICE');
    test({...episode,price:'Bundle\nFree'},'EXTRA');
    test({...episode,price:'同捆包\n免费'},'EXTRA');
    test({...episode,price:'Free'},'WAIT_BASE');
    test({...episode,sameContainer:true,price:'Base Game\n$9.99\nFree'},'WAIT_BASE');
    test({...episode,others:['Get','Add to Cart']},'WAIT_MULTIPLE');
    test({...episode,others:['Buy Now']},'WAIT_MULTIPLE');
    test({...episode,noTitle:true},'WAIT_TITLE');
    test({...episode,noButton:true},'WAIT_BUTTON');
    test({...episode,disabled:true},'WAIT_DISABLED');
    test({...episode,noTitle:true,notice:'Enter your date of birth'},'VERIFY');
    test({...episode,noTitle:true,notice:'请输入您的出生日期'},'VERIFY');
    test({...episode,noTitle:true,notice:'Too many requests'},'LIMIT');
    test({...episode,noTitle:true,dialog:true},'VERIFY');
    test({...episode,checkout:true},'CHECKOUT');
}
const bundle={label:'Get',price:'Bundle\n3 out of 10: Season One\nFree'};
const soundtrack={label:'Buy Now',price:'Add-On\nSeason One: Original Soundtrack\n$9.99'};
const ownedDLC={label:'In Library',price:'DLC\nFree'};
for(const slug of ['3-out-of-10-ep-5','the-sims-4','poppy-playtime-chapter-1-88240e']){
    const title=index.find(g=>g.Slug===slug).Title;
    const target={slug,title,price:'Base Game\nMay include in-app purchases\nFree',
        job:{slug,titles:[title],diagnose:true},others:[soundtrack,bundle,ownedDLC]};
    test(target,'GET');
    test({...target,extraFirst:true},'GET');
    test({...target,untaggedExtra:true},'GET');
    test({...target,untaggedMain:true},'GET');
    test({...target,job:{...target.job,click:false}},'READY');
    test({...target,job:{...target.job,click:false,checkOnly:true}},'WAIT');
    test({...target,button:'In Library',job:{...target.job,click:false,checkOnly:true}},'OWNED');
    test({...target,button:'已在库中',price:'基础游戏',others:[{label:'获取',price:'同捆包\n免费'}]},'OWNED');
    test({...target,button:'Buy Now',price:'Base Game\n$4.99'},'PAID');
    test({...target,price:'Base Game\n$4.99'},'WAIT_PRICE');
    test({...target,price:'Base Game\n$4.99\nFree'},'WAIT_PRICE');
    test({...target,price:'Base Game\n-100%\n$4.99\nFree'},'GET');
    test({...target,price:'Base Game\nFree\nRequires subscription'},'EXTRA');
    test({...target,price:'Free'},'WAIT_BASE');
    test({...target,localTitle:title+' Deluxe Edition'},'WAIT_BUTTON');
    test({...target,href:'/zh-CN/p/different-edition?lang=zh-CN'},'WAIT_BUTTON');
    test({...target,offerHref:'/p/different-edition'},'WAIT_BUTTON');
    test({...target,offerHref:'/p/'+slug},'GET');
    test({...target,title:title+' Deluxe Edition'},'MISMATCH');
    test({...target,localTitle:title},'GET');
    test({...target,others:[{label:'Get',price:'Base Game\nFree',inside:'[data-testid="related-products"]'}]},'GET');
    test({...target,others:[{label:'Get',price:'Free',inside:'[data-testid="bundle-card"]'}]},'GET');
    test({...target,others:[{label:'Get',price:'Free',tags:['Add-On']}]},'GET');
    for(const other of [{label:'Unknown'},{label:'Get',price:'Free'},{label:'Buy Now',price:'Base Game\n$4.99'},
        {label:'Get',price:'Base Game\nFree'},{label:'Get',price:'Base Game\nBundle\nFree'},
        {label:'In Library',price:'Base Game'},{label:'Get',price:'Base Game\nFree',inside:'[data-testid="offer-card"]'}]){
        test({...target,others:[bundle,other]},'WAIT_MULTIPLE');
    }
    test({...target,others:[{label:'Get',price:'Base Game\nFree'}],untaggedExtra:true},'WAIT_MULTIPLE');
}
// Reproduce the sidebar and carousel ownership buttons seen on Epic's product pages.
const otherEdition={label:'In Library',inside:'article',price:'Edition\n$39.99',links:[['Deluxe Edition','/p/deluxe']]};
const common={button:'In Library',disabled:true,price:'Base Game\nMay include in-app purchases\nFree',job:{diagnose:true}};
for(const slug of ['pinball-m-755276','sphere-guider-e20c86','poppy-playtime-chapter-1-88240e','sof-enemy-from-the-future-13cb5d',
    'shardbound-504243','wildgate-2e3419','rennsport-3776b8','the-sims-4']){
    const title=index.find(g=>g.Slug===slug).Title;
    const a={...common,slug,title,job:{slug,titles:[title],diagnose:true,review:true,click:false}};
    const copy={label:'In Library',inside:'article',price:'Free',links:[[title,'/p/'+slug]]};
    test({...a,others:[copy]},'OWNED');
    test({...a,extraFirst:true,others:[copy,{label:'Add to Cart',price:'$39.99'},ownedDLC,otherEdition]},'OWNED');
    test({...a,untaggedExtra:true,others:[copy,otherEdition]},'OWNED');
    test({...a,button:'已在库中',price:'基础游戏\n免费',others:[{...copy,label:'已拥有',price:'基础游戏\n免费'}]},'OWNED');
    test({...a,others:[{...copy,links:[['','/p/'+slug],[title,'https://store.epicgames.com/en-US/p/'+slug+'?lang=en-US']]}]},'OWNED');
    test({...a,others:[copy],job:{...a.job,checkOnly:true}},'OWNED');
    test({...a,others:[copy],job:{...a.job,click:true}},'OWNED');
    test({...a,others:[copy,otherEdition],button:'Get',disabled:false},'WAIT_MULTIPLE');
    test({...a,others:[{...copy,label:'Get'}]},'WAIT_MULTIPLE');
    test({...a,others:[copy,{label:'In Library',price:'Base Game'}]},'WAIT_MULTIPLE');
}
const duplicate={label:'In Library',price:'Free',inside:'article',links:[['Gift Game','/p/gift-game']]};
for(const inside of ['article','li','[role="article"]','[role="listitem"]','[data-testid="offer-card"]','[data-testid="edition-card"]']){
    test({...common,others:[{...duplicate,inside}]},'OWNED');
    test({...common,others:[{...duplicate,inside,label:'Get',price:'Base Game\nFree'}]},'WAIT_MULTIPLE');
}
for(const changes of [{links:[]},{inside:null},{links:[['Gift Game','/p/other']]},{links:[['Other Game','/p/gift-game']]},
    {links:[['Gift Game','https://example.test/p/gift-game']]},{links:[['Gift Game','/p/gift-game'],['Other','/p/other']]},
    {label:'Buy Now'},{label:'Unknown'},{price:'Base Game\nFree',links:[['Other Game','/p/other']]},
    {localTitle:'Unknown'},{price:'Requires subscription'},{links:[['','/p/gift-game']]}]){
    test({...common,others:[{...duplicate,...changes}]},'WAIT_MULTIPLE');
}
test({...common,price:'Free',others:[duplicate]},'WAIT_MULTIPLE');
test({...common,others:[duplicate],localTitle:'Different'},'WAIT_MULTIPLE');
test({...common,others:[duplicate],offerHref:'/p/different'},'WAIT_MULTIPLE');
test({...common,others:[duplicate],dialog:true},'VERIFY');
test({...common,others:[duplicate],dialog:unavailable},'REGION');
test({...common,others:[duplicate],checkout:true},'CHECKOUT');
test({...common,others:[duplicate],title:'Wrong title'},'MISMATCH');
test({...common,others:[otherEdition]},'OWNED');
test({...common,others:[{...otherEdition,price:'$39.99'}]},'OWNED');
test({others:[{...otherEdition,label:'Buy Now'}]},'GET');
test({others:[{...otherEdition,label:'Buy Now',price:'$39.99'}]},'WAIT');
test({others:[{...otherEdition,label:'Get',price:'Base Game\nFree'}]},'WAIT');
test({others:[{...duplicate,label:'Get'}]},'WAIT');
test({others:[{label:'Add to Cart',sibling:true}],sameContainer:true},'GET');
test({...common,others:[duplicate,{label:'Add to Cart',sibling:true}]},'OWNED');
test({price:'Base Game\n-100%\n$40\n$20\nFree'},'WAIT');
test({price:'Base Game\n$4.99\n-100% off DLC\nFree'},'WAIT');
test({offerHref:'https://example.test/p/gift-game'},'WAIT');
const login=['Sign in','https://store.epicgames.com/login?redirect=/p/gift-game'];
const review={review:true,click:false,diagnose:true};
test({job:review,login},'SIGNIN');
test({job:{...review,click:true},login},'SIGNIN');
test({job:{...review,click:true}},'READY');
test({job:{click:'true'}},'READY');
test({job:review,login:['登录','/zh-CN/login']},'SIGNIN');
test({job:{signed:true},login},'SIGNIN');
test({job:{signed:true,click:false},login},'SIGNIN');
test({job:{signed:true},login:['Sign in','/p/login']},'GET');
test({job:review,login:['Sign In','https://host.invalid/login']},'READY');
test({job:review,login:['Support','/login']},'READY');
test({job:review,login:['Sign in','/p/login']},'READY');
test({job:review,login,button:'In Library'},'OWNED');
test({job:review,login,dialog:unavailable},'REGION');
test({job:review,login,price:'Base Game\n$60.00'},'WAIT_PRICE');
test({job:{click:false},login},'READY');
console.log('Product checks: '+count+' passed');
