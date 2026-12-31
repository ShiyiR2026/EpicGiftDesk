'use strict';
// Offline only. Use the production scraper with a small, deterministic DOM model.
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const read = name => fs.readFileSync(__dirname+'/'+name,'utf8');
const fixture = JSON.parse(read('verified.json'));
const script = new vm.Script('('+read('browse.js')+')(job)', {filename:'browse.js'});
const host = 'https://store.epicgames.com';
const pathFor = (deals,offset=0) => '/browse?category=Game&count=40&priceTier='+
    (deals?'tierDiscouted&sortBy=currentPrice&sortDir=ASC':'tierFree&sortBy=releaseDate&sortDir=DESC')+
    '&start='+offset+'&lang=en-US';
const title = 'Sample Puzzle', slug = 'sample-puzzle';
const discounted = fixture.filter(g=>g.Discount);
const regular = fixture.filter(g=>!g.Discount);
const rows = g => ({title:g.Title, slug:g.Slug, discount:g.Discount});
const names = data => (data?.Items || []).map(x=>x.Title);
let passed = 0;
const errors = [];
function test(label, procedure){
    try { procedure(); passed++; }
    catch(e) { errors.push(label+'  '+e.message); }
}
class Node {
    constructor(tag, attrs={}, text='', hidden=false){
        this.localName=tag;
        this.tagName=tag.toUpperCase();
        this.attrs=attrs;
        this.hidden=hidden;
        this.bodyText=text;
        this.children=[];
        this.parentElement=null;
        this.isConnected=true;
    }
    get textContent(){return [this.bodyText,...this.children.map(c=>c.textContent)].filter(Boolean).join('');}
    get innerText(){
        if(!this.checkVisibility())return this.textContent;
        return [this.bodyText,...this.children.filter(c=>c.checkVisibility()).map(c=>c.innerText)].filter(Boolean).join('\n');
    }
    get href(){return new URL(this.getAttribute('href'),host).href;}
    add(...nodes){
        for(const child of nodes){this.children.push(child);child.parentElement=this;}
        return this;
    }
    getAttribute(key){return this.attrs[key]??null;}
    hasAttribute(key){return key in this.attrs;}
    checkVisibility(opts){return !this.hidden && !(opts?.opacityProperty && this.transparent) && (!this.parentElement || this.parentElement.checkVisibility(opts));}
    getClientRects(){return this.checkVisibility()?[{width:180,height:98}]:[];}
    matches(selector){
        return selector.split(',').some(token=>{
            token=token.trim();
            if(token==='*')return true;
            const m=token.match(/^([a-z0-9-]+)?(?:\[([\w-]+)(?:([*^$]?=)["']?([^'"\]]*)["']?)?\])?$/i);
            if(!m)throw Error('DOM mock needs a new selector: '+token);
            const [,tag,attr,op,key]=m;
            if(tag && tag.toLowerCase()!==this.localName)return false;
            if(!attr)return true;
            if(!this.hasAttribute(attr))return false;
            const value=this.getAttribute(attr);
            if(!op)return true;
            if(op==='*=')return value.includes(key);
            if(op==='^=')return value.startsWith(key);
            if(op==='$=')return value.endsWith(key);
            return value===key;
        });
    }
    closest(selector){return this.matches(selector)?this:this.parentElement?.closest(selector)||null;}
    querySelectorAll(selector){
        const result=[];
        for(const child of this.children){
            if(child.matches(selector))result.push(child);
            result.push(...child.querySelectorAll(selector));
        }
        return result;
    }
    querySelector(selector){return this.querySelectorAll(selector)[0]||null;}
}
const node=(...args)=>new Node(...args);
function card(spec){
    const opts={slug,title,tag:'li',kind:'Base Game',layout:'split',...spec};
    const href=opts.href||'/p/'+opts.slug;
    const link=node('a',{href},'',opts.hidden);
    if(opts.overlay){
        link.transparent=true;
        link.add(node('h2',{},opts.linkName||opts.title));
    }
    const text=opts.title;
    const body=opts.tag==='a'?link:node(opts.tag,opts.tag==='div'?{'data-testid':'offer-card'}:{},'',opts.cardHidden).add(link);
    if(opts.layout==='joined')body.add(node('div',{},opts.kind+' '+text));
    if(opts.layout==='flat')body.add(node('div',{},opts.kind+' '+text+' '+(opts.discount?'-100%$24.99*Free':'Free')));
    if(opts.layout==='flatSplit')body.add(node('div',{},opts.kind),node('div',{},text+' -100% $12.99 Free'));
    if(opts.layout==='split')body.add(node('div',{},opts.kind),node('div',{},text));
    if(opts.layout==='title'||opts.layout==='aria'){
        link.attrs[opts.layout==='aria'?'aria-label':'title']=text;
        body.add(node('span',{},opts.kind),node('div',{},text+' First Run'));
    }
    if(opts.layout==='heading'){
        body.add(node('div',{},opts.kind),node('div',{},text+' Now On Epic'),node('h3',{},text));
    }
    if(opts.layout==='linkText'){
        link.bodyText=text;
        body.add(node('div',{},opts.kind+' '+text));
    }
    if(opts.layout==='testId')body.add(node('div',{},opts.kind),node('span',{'data-testid':'offer-card-title'},text));
    if(opts.picture)body.add(node('img',{src:opts.picture}));
    if(opts.duplicate)body.add(node('a',{href:href+'?tracking=1'}));
    if(opts.second)body.add(node('a',{href:'/p/'+opts.second}));
    if(opts.group)body.add(node('div',{'aria-label':opts.group,role:opts.role||'group'},'',opts.groupHidden));
    if(opts.secondGroup)body.add(node('div',{'aria-label':opts.secondGroup,role:'group'}));
    if(opts.badge)body.add(node('span',{},opts.badge));
    if(opts.hiddenFree)body.add(node('span',{},'Free',true));
    const price=opts.price??(opts.discount?'-100%$4.99*Free':'Free');
    if(price&&!opts.layout.startsWith('flat'))body.add(node('span',{'data-testid':'price'},price));
    return body;
}
function run(cards,opts={}){
    const {deals=false,offset=0,links=[],path=pathFor(deals,offset),origin=host}=opts;
    const document=node('document');
    const main=opts.noMain?document:opts.mainFocus?node('div',{id:'main-focus'}):node('main');
    if(main!==document)document.add(main);
    if(opts.outside)document.add(card({slug:'advert',title:'Outside'}));
    const location=new URL(path,origin);
    main.add(...cards.map(card));
    for(const page of links){
        const href=typeof page==='number'?pathFor(deals,page):page.href;
        main.add(node('a',{href},'Next',!!page.hidden));
    }
    const window={location}; window.top=window;
    const result=script.runInNewContext({document,window,location,URL,job:{deals,offset},
        getComputedStyle:e=>({visibility:e.checkVisibility()?'visible':'hidden',display:e.hidden?'none':'block',opacity:e.transparent?'0':'1',pointerEvents:'auto'})
    },{timeout:1000});
    return JSON.parse(JSON.stringify(result));
}
const beside = (extra,opts) => names(run([{title:'Valid',slug:'valid'},extra],opts));
const mixed = [
    {title:'Regular',slug:'regular',price:'$24.99'},
    {title:'Tiny Discount',slug:'cheap',price:'-90%$0.99*$0.09'},
    {title:'Non-Sale',slug:'ordinary',price:'Free'},
    {title:'Test Drive',slug:'demo-product',kind:'Demo',price:'-100%$3.99*Free'},
    {title:'Extension',slug:'addon',kind:'Add-On',price:'-100%$1.99*Free'},
    {title:'Weekend',slug:'weekend',discount:true,badge:'Free Weekend'}
];
test('all seven real promotion titles including six beyond weekly',()=>{
    const r=run([...discounted.map(rows),...mixed],{deals:true,links:[40]});
    assert.equal(discounted.length,7);
    assert.deepEqual(r.Items.map(x=>x.Slug),discounted.map(g=>g.Slug));
    assert.deepEqual(names(r),discounted.map(g=>g.Title));
    assert.ok(r.Items.every(g=>g.Discount===true && g.EndUtc===null));
    assert.equal(r.More,false);
});
test('free shelf keeps discounted rows separate from seven standard free games',()=>{
    const result=run(fixture.map(rows));
    assert.equal(regular.length,7);
    assert.deepEqual(result.Items.map(g=>[g.Title,g.Slug,g.Discount]),fixture.map(g=>[g.Title,g.Slug,g.Discount]));
});
test('discount-only shelf does not accept ordinary free item',()=>{
    const r=run([{discount:true},{slug:'orig',title:'Free Item'}],{deals:true});
    assert.deepEqual(names(r),[title]);
});
test('entirely nonzero discounted first page is a valid empty result',()=>{
    const r=run([mixed[1]],{deals:true,links:[40]});
    assert.deepEqual(r.Items,[]);
    assert.equal(r.More,false);
});
test('no results on a missing or unrelated page',()=>assert.equal(run([]),null));
test('no results when there are no usable base games',()=>assert.equal(run([{kind:'Add-On'},{slug:'b',kind:'Demo'}]),null));
for(const tag of ['li','article','div','a'])test('container '+tag,()=>assert.deepEqual(names(run([{tag}])),[title]));
for(const layout of ['joined','split','title','aria','heading','linkText','testId'])
    test('name from '+layout,()=>assert.deepEqual(names(run([{layout,badge:'First Run'}])),[title]));
for(const layout of ['flat','flatSplit'])
    test('full price block on title line '+layout,()=>assert.deepEqual(names(run([{layout,discount:true}],{deals:true})),[title]));
test('single line base game title and free price',()=>assert.deepEqual(names(run([{layout:'flat'}])),[title]));
test('li with empty anchor, joined title and inline discount',()=>{
    const result=run(discounted.map(g=>({...rows(g),layout:'joined',price:'-100%$29.99*Free'})),{deals:true});
    assert.deepEqual(names(result),discounted.map(g=>g.Title));
});
for(const [kind,price] of [['基础游戏','免费'],['主游戏','免费*'],['本体游戏','￥0 免费'],['BASE GAME','Free']])
    test('label '+kind,()=>assert.deepEqual(names(run([{kind,price}])),[title]));
for(const price of ['-100%$19.99*Free','− 100 % £12 Free','–100% ￥18 免费','-100%\n€17.99\nFree*'])
    test('100 percent '+price,()=>assert.equal(run([{price}],{deals:true}).Items[0].Discount,true));
for(const kind of ['Add-On','Game Demo','Demo','Bundle','Subscription','试玩版','附加内容','捆绑包','订阅','Software'])
    test('exclude '+kind,()=>assert.deepEqual(beside({kind}),['Valid']));
for(const badge of ['Demo','Trial','Free Weekend','Playtest','Pre-register','Starter Pack','DLC','限时畅玩','试玩','免费周末','附加内容','原声带','预注册'])
    test('exclude badge '+badge,()=>assert.deepEqual(beside({badge}),['Valid']));
for(const price of ['$0.01','-90%$1.00*$0.10','-50%\n$9.99\nFree','¥1.00','-99% Free','','Coming Soon'])
    test('reject normal or ambiguous price '+price,()=>assert.deepEqual(beside({price}),['Valid']));
test('do not treat a game name ending in Free as a price',()=>assert.deepEqual(beside({title:'Break Free',price:'$8.99'}),['Valid']));
test('joined title ending in Free with a nonzero price',()=>assert.deepEqual(beside({layout:'joined',title:'Break Free',price:'$0.01'}),['Valid']));
test('valid title ending in Free with a separate free price',()=>assert.deepEqual(names(run([{layout:'joined',title:'Break Free'}])),['Break Free']));
test('free line contradicted by nonzero normal price',()=>assert.deepEqual(beside({price:'Free\nUSD 0.09'}),['Valid']));
for(const price of ['-100%$29.99 $1.00 Free','-100% ￥20 1元 免费','Free\n12 EUR','Free\n₹79'])
    test('ambiguous nonzero price '+price,()=>assert.deepEqual(beside({price}),['Valid']));
test('discount may show one original and a zero price',()=>assert.deepEqual(names(run([{price:'-100% $29.99 $0.00 Free'}])),[title]));
test('ignore overlong CDN address',()=>assert.equal(run([{picture:'https://cdn1.epicgames.com/'+ 'a'.repeat(2048)}]).Items[0].Image,null));
test('hidden price is not proof of zero',()=>assert.deepEqual(beside({price:'$8.99',hiddenFree:true}),['Valid']));
test('hidden product anchor is ignored',()=>assert.deepEqual(beside({hidden:true}),['Valid']));
test('hidden card is ignored',()=>assert.deepEqual(beside({cardHidden:true}),['Valid']));
test('ignore ads outside main',()=>assert.deepEqual(names(run([{}],{outside:true})),[title]));
test('fallback without main',()=>assert.deepEqual(names(run([{}],{noMain:true})),[title]));
test('duplicate links and repeated slugs yield one card',()=>{
    const r=run([{duplicate:true},{href:'/zh-CN/p/'+slug+'/?lang=zh-CN'}]);
    assert.equal(r.Count,1);assert.deepEqual(names(r),[title]);
});
test('never attribute one free price to two products',()=>assert.deepEqual(beside({second:'another-product'}),['Valid']));
test('store locale path, slug case and query',()=>{
    const r=run([{href:'/en-US/p/MY_Title-123/?lang=en-US'}],{path:'/en-US'+pathFor(false)});
    assert.equal(r.Items[0].Slug,'my_title-123');
});
for(const href of ['https://store.epicgames.com.evil.test/p/fake','//example.org/p/fake','http://store.epicgames.com/p/fake',
    'https://store.epicgames.com:7777/p/sample','/p/game/bundle','/p/not%2Fslug','/p/-x','/p/[]','/bundle/some'])
    test('reject product URL '+href,()=>assert.deepEqual(beside({href}),['Valid']));
for(const picture of ['https://cdn1.epicgames.com/offer/game.jpg','https://cdn2.unrealengine.com/game.png',
    'https://cdn1.epicgames.com.evil.test/p.jpg','http://cdn1.epicgames.com/file','data:image/png,abcd'])
    test('image source '+picture,()=>assert.equal(run([{picture}]).Items[0].Image,
        /^https:\/\/cdn[12]\.(epicgames|unrealengine)\.com\//.test(picture)?picture:null));
test('first page with fewer than 40 records and a next link',()=>assert.equal(run([{}],{links:[40]}).More,true));
test('middle page with explicit links',()=>assert.equal(run([{}],{offset:40,links:[0,80,120]}).More,true));
test('last page with only a previous link',()=>assert.equal(run([{}],{offset:40,links:[0]}).More,false));
test('no phantom 40-step pagination for unrelated links',()=>assert.equal(run([{}],{links:[20,80,-40]}).More,false));
test('hidden link cannot produce a phantom next page',()=>assert.equal(run([{}],{links:[{href:pathFor(false,40),hidden:true}]}).More,false));
test('add-on link is not the next game page',()=>assert.equal(run([{}],{links:[{href:pathFor(false,40).replace('Game','AddOn')}]}).More,false));
test('external next-page link',()=>assert.equal(run([{}],{links:[{href:'https://example.org'+pathFor(false,40)}]}).More,false));
test('discount page is not next regular page',()=>assert.equal(run([{}],{links:[{href:pathFor(true,40)}]}).More,false));
test('out of order prices are not valid sale pagination',()=>assert.equal(run([{discount:true}],{deals:true,links:[{href:pathFor(true,40).replace('ASC','DESC')}]}).More,false));
test('user info is not accepted in a next link',()=>assert.equal(run([{}],{links:[{href:'https://test@store.epicgames.com'+pathFor(false,40)}]}).More,false));
test('39 cards without navigation use fallback',()=>assert.equal(run(Array.from({length:39},(_,i)=>({slug:'a'+i}))).More,true));
test('full discount page continues when no paid item is seen',()=>assert.equal(run(discounted.map(rows),{deals:true,links:[40]}).More,true));
for(const origin of ['http://store.epicgames.com','https://www.epicgames.com','https://store.epicgames.com.example.org'])
    test('untrusted source '+origin,()=>assert.equal(run([{}],{origin}),null));
for(const [label,path] of [
    ['category',pathFor(true).replace('Game','AddOn')],['wrong route',pathFor(true).replace('browse','free-games')],
    ['tier',pathFor(true).replace('tierDiscouted','tierFree')],['sort field',pathFor(true).replace('currentPrice','releaseDate')],
    ['sort direction',pathFor(true).replace('ASC','DESC')],['wrong page',pathFor(true,40)],
    ['duplicate page parameters',pathFor(true,0)+'&start=40'],['duplicate tier',pathFor(true,0)+'&priceTier=tierFree'],
    ['invalid count',pathFor(true,0).replace('count=40','count=100')],['malformed page',pathFor(true,'bad')],['fractional offset',pathFor(true,'1.5')]])
    test('reject '+label,()=>assert.equal(run([{discount:true}],{deals:true,path}),null));
const cnLabel='免费，原价为 ¥98.00，-100%。优惠截止于2027/1/1 GMT+8 00:00。';
const cnSale={kind:'基础游戏',title:"Another Crab's Treasure",slug:'another-crabs-treasure-643c46',overlay:true,group:cnLabel,price:''};
const cnPath='/browse?category=Game&count=40&priceTier=tierFree&sortBy=releaseDate&sortDir=DESC&start=0&lang=zh-CN';
const nextCN='/browse?lang=zh-CN&sortBy=releaseDate&sortDir=DESC&priceTier=tierFree&category=Game&count=40&start=40';
test('Chinese main-focus and price group with a transparent link',()=>{
    const r=run([cnSale,{kind:'基础游戏',title:'Brick Frenzy',slug:'brick-frenzy-0c7c7e',overlay:true,price:'免费'}],
        {path:cnPath,links:[{href:nextCN}],mainFocus:true,outside:true});
    assert.deepEqual(r.Items.map(x=>[x.Title,x.Lang,x.Discount]),[[cnSale.title,'zh-CN',true],['Brick Frenzy','zh-CN',false]]);
    assert.equal(r.More,true);
});
test('English sale label with original price',()=>assert.equal(run([{...cnSale,group:'Free, original price $19.99, -100%. Sale ends Jan 1, 2027.'}],{deals:true}).Items[0].Discount,true));
test('do not count price group and visual label twice',()=>assert.deepEqual(names(run([{...cnSale,price:'-100% ¥98.00 免费'}])),[cnSale.title]));
test('transparent link title must match a visible name',()=>assert.deepEqual(beside({...cnSale,linkName:'Other'}),['Valid']));
test('hidden parent suppresses transparent link',()=>assert.deepEqual(beside({...cnSale,cardHidden:true}),['Valid']));
test('invisible group is not a price',()=>assert.deepEqual(beside({...cnSale,groupHidden:true}),['Valid']));
test('non-price role is not a price',()=>assert.deepEqual(beside({...cnSale,role:'button'}),['Valid']));
test('conflicting visible charge',()=>assert.deepEqual(beside({...cnSale,price:'¥1.00'}),['Valid']));
test('conflicting accessible charge',()=>assert.deepEqual(beside({...cnSale,secondGroup:'¥1.00'}),['Valid']));
test('incomplete Chinese discount',()=>assert.deepEqual(beside({...cnSale,group:cnLabel.replace('100%','90%')}),['Valid']));
test('incomplete Chinese original price',()=>assert.deepEqual(beside({...cnSale,group:cnLabel.replace('¥98.00','')}),['Valid']));
test('wrong tier despite price group',()=>assert.equal(run([cnSale],{path:cnPath.replace('tierFree','tierDiscouted')}),null));
console.log('Store browse tests: '+passed+' passed, '+errors.length+' failed.');
if(errors.length){console.error(errors.join('\n'));process.exitCode=1;}
