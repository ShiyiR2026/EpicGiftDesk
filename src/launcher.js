(function launcherNotice(kind) {
    'use strict';
    // This recognizer never clicks a link, closes a dialog or asserts ownership.
    const visible=e=>e && e.getClientRects().length && getComputedStyle(e).visibility==='visible' &&
        (!e.checkVisibility || e.checkVisibility({opacityProperty:true,visibilityProperty:true}));
    const find=(sel,scope=document)=>Array.from(scope.querySelectorAll(sel)).filter(visible);
    const text=e=>String(e?.innerText||'').normalize('NFKC').replace(/[\u200B\u2060\uFEFF]/g,'').replace(/\s+/g,' ').trim();
    const dialogs=find('[role="dialog"],[role="alertdialog"],[aria-modal="true"],dialog[open],[data-testid="launcher-modal"],[data-testid="download-launcher-modal"]');
    const controls='button,a[href],[role="button"]';
    const prompt=el=>{
        const t=text(el);
        if(!t || t.length>1250 || el.closest?.('nav,footer,[hidden],[inert],[aria-hidden="true"],[data-testid="product-description"],[data-testid="related-products"]'))return false;
        const choices=find(controls,el);
        const named=/epic\s*(?:games?|游戏|遊戲)?\s*(?:(?:客户端|客戶端|[启啟]動器|启动器|launcher))|epic\s*(?:游戏|遊戲)商城\s*(?:启动器|啟動器|客户端|客戶端)/i.test(t);
        const hasClient=choices.some(e=>/^com\.epicgames\.launcher:|^epicgameslauncher:/i.test(e.getAttribute('href')||''));
        const question=/(?:got (?:the )?epic games\b|(?:do you (?:already )?have|have you (?:already )?(?:installed|downloaded)|is (?:the )?)\s*(?:the )?epic.{0,36}(?:launcher|installed|games\s*\?)|[您你](?:已经|已經)?(?:是否|有|拥有|擁有).{0,10}epic.{0,35}[?吗嗎]|(?:是否|有[没沒]有|有[无無]|已[经經]?|[您你]有).{0,22}(?:安装|安裝|下载|下載|拥有|擁有).{0,20}epic|epic.{0,24}(?:安装|安裝|下载|下載).{0,8}[?吗嗎])/i.test(t);
        const open=choices.some(e=>/(?:\b(?:open|launch|already installed|i have)\b|打开|開啟|开启|啟動|启动|已[经經]?(?:安装|安裝|下载|下載))/i.test(text(e)));
        const download=choices.some(e=>/^(?:(?:no,? |否[,，]? ?)?(?:download|install|下载|安裝|安装|下載)|我还没|我還沒|还未安装|尚未安装|没有安装|我没有)/i.test(text(e)) ||
            e.hasAttribute?.('download') || /\/download(?:[/?#]|$)/i.test(e.getAttribute('href')||''));
        return (question && (named || hasClient || /got (?:the )?epic games\b/i.test(t) || /epic\s*(?:games|游戏商城|遊戲商城)/i.test(t))) ||
            ((named || hasClient) && (open || hasClient) && download) ||
            ((named || hasClient) && (open || download) && /added to (?:your )?library|thanks? for your (?:order|purchase)|已(?:添加|加入).{0,8}库|购买成功|感谢.{0,6}购/.test(t.toLowerCase()));
    };
    let candidates=dialogs;
    if(!dialogs.length){
        // Some desktop layouts use a heading and buttons in an unlabelled overlay.
        candidates=[];
        for(const h of find('h1,h2,h3,[role="heading"]')){
            if(!/epic|启动器|啟動器|客户端|客戶端/i.test(text(h)) || h.closest?.('nav,header,footer,article,[data-testid="product-description"]'))continue;
            for(let box=h.parentElement,i=0;box && box!==document.body && i<4;box=box.parentElement,i++){
                if(text(box).length>1250)break;
                if(find(controls,box).length>=1 && prompt(box)){candidates.push(box);break;}
            }
        }
    }
    if(!candidates.some(prompt))return '';
    const t=candidates.map(text).join(' ');
    if(/too many requests|rate limit|too many (?:free )?games|请求过于频繁|操作过于频繁|无法再.{0,10}免费游戏|领取.{0,10}达到上限/i.test(t))return 'LIMIT';
    if(dialogs.some(e=>!prompt(e)) || find('input[type="password"],input[autocomplete="one-time-code"],[data-testid="age-gate"],[data-testid="eula"],iframe[src*="captcha"],iframe[src*="challenges.cloudflare.com"],.payment-eula,.payment-pin-code__input').length ||
       /captcha|verify (?:you|your)|date of birth|sign in|log in|\beula\b|accept the terms|agree to|verification code|验证码|人机验证|年龄验证|出生日期|登录|登入|同意|协议|家长控制/i.test(t))return 'VERIFY';
    if(find('button,[role="button"],.payment-order-confirm__btn').some(e=>/^(?:place order|提交订单|确认下单|下单)$/i.test(text(e))) ||
       find('.payment-methods,.payment-wallet,[data-testid="payment-method"],input[autocomplete^="cc-"]').length)return 'UNSAFE';
    if(kind==='product' && find('#webPurchaseContainer iframe,iframe[src*="/purchase"]').length)return 'CHECKOUT';
    return 'LAUNCHER';
})
