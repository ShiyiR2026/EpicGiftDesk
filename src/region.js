(function regionNotice(kind) {
    'use strict';
    // Only interpret explicit store notices, never arbitrary mentions in reviews or descriptions.
    const visible = e => e && e.getClientRects().length && getComputedStyle(e).visibility === 'visible' &&
        (!e.checkVisibility || e.checkVisibility({opacityProperty:true,visibilityProperty:true}));
    const find = sel => Array.from(document.querySelectorAll(sel)).filter(visible);
    const modal = '[role="dialog"],[role="alertdialog"],[aria-modal="true"],dialog[open]';
    const ignore = 'footer,nav,li,aside,[hidden],[inert],[aria-hidden="true"],[data-testid="offer-card"],[data-testid="related-products"],[data-testid="product-description"]';
    const text = e => String(e?.innerText || '').normalize('NFKC').replace(/[\u200b\u2060\ufeff]/g,'').trim();
    const zh = {當:'当',該:'该',內:'内',區:'区',國:'国',無:'无',暫:'暂',時:'时',遊:'游',戲:'戏',購:'购',買:'买',產:'产',於:'于',帳:'账',戶:'户',臺:'台',這:'这',獲:'获',領:'领',適:'适',與:'与',訪:'访',問:'问',現:'现',開:'开',放:'放',銷:'销',販:'贩'};
    const cn = s=>s.replace(/\s+/g,'').replace(/[^\x00-\x7F]/g,c=>zh[c] || c);
    const target = '(?:该|此|本|这款|这个)?(?:内容品?|商品|产品|项目|游戏|物品)';
    const area = '(?:当前|目前|现在|现时)?(?:在|于)?(?:当前|目前|现在)?(?:(?:您|你|您的|你的)(?:账户|账号)?(?:所在)?的?)?(?:当前|当地|所属)?(?:平台(?:或是|和|或|及|与|/))?(?:国家(?:或|和|及|/))?(?:地区|区域|国家)';
    const denied = '(?:目前|当前|暂时|现在|暂|尚)?(?:不可用|无法(?:使用|购买|获取|领取|访问|提供|下载|游玩)|不(?:能|可)(?:使用|购买|获取|领取|访问|下载|游玩)|不(?:予)?(?:提供|开放|销售|发售)|未(?:提供|开放|发售))';
    const chinese = new RegExp('^(?:很抱歉[,，]?|抱歉[,，]?)?(?:'+target+area+denied+'|'+area+'[,，]?'+target+denied+'|'+area+denied+'(?:该|此|本|这款|这个)?(?:内容品?|商品|产品|游戏)?'+'|'+target+'(?:目前|当前|暂时)?无法在'+area+'(?:使用|购买|获取|领取|访问|下载|游玩))$');
    const english = /^(?:sorry,? )?(?:(?:this|the) )?(?:(?:content|game|item|product|offer|title) )?(?:is )?(?:(?:currently|presently|temporarily) )?(?:unavailable|not (?:currently )?available|not offered|cannot be (?:purchased|claimed|downloaded)) (?:for purchase |to purchase )?(?:in|for|on|to) (?:your |this |the )?(?:current )?(?:platform (?:or |and |\/ )?)?(?:(?:country|location)(?: or |\/))?(?:region|country|location|territory)$/i;
    function matches(s){
        const line=s.replace(/\s+/g,' ').trim().replace(/[.!。！]+$/,'').trim();
        if(!line || line.length>180 || /可能|也许|或许|\b(?:may|might|if)\b/i.test(line))return false;
        return english.test(line.replace(/\bisn't\b/i,'is not')) || chinese.test(cn(line));
    }
    const has = s => s.length<650 && (matches(s) || s.split(/\r?\n/).some(matches));
    const dialogs=find(modal);
    const body=text(document.body);
    const top = find('h1,h2,[role="heading"],[role="alert"],[role="status"],[data-testid="error-message"],[data-testid="region-block"],.payment-error,.payment-error__message');
    const notices=dialogs.length ? dialogs : top;
    const primary=notices.some(e=>!e.closest?.(ignore) && has(text(e)));
    const buttons='[data-testid="purchase-cta-button"],.payment-order-confirm__btn,[data-testid="place-order"]';
    // Plain error pages sometimes have only a line of text and a "Back To Store" link.
    const bare=!dialogs.length && body.length<400 && !find(buttons+', [data-testid="offer-card"],[data-testid="related-products"],[data-testid="product-description"]').length &&
        has(body) && !top.some(e=>e.closest?.(ignore) && has(text(e)));
    if(!primary && !bare)return '';
    const gateText=dialogs.map(text).join('\n')+'\n'+body.slice(0,4000);
    if(/too many requests|too many (?:free )?games|rate limit exceeded|无法再.{0,10}免费游戏|操作过于频繁|请求过于频繁|领取.{0,10}达到上限/i.test(gateText))return 'LIMIT';
    if(find('input[type="password"],input[autocomplete="one-time-code"],iframe[src*="captcha"],iframe[src*="challenges.cloudflare.com"],[data-testid="age-gate"],[data-testid="eula"],.payment-pin-code__input').length ||
       /(?:verify (?:your|you are)|enter your (?:birthday|date of birth)|verification code|captcha|please sign in|accept the terms|年龄验证|出生日期|人机验证|验证码|请先登录|请登录|请阅读并同意|请接受.{0,20}协议)/i.test(gateText) ||
       dialogs.some(e=>!has(text(e)) || /(?:\bsign in\b|\blog in\b|agree to|consent|登录|同意|家长控制)/i.test(text(e))))return 'VERIFY';
    if(kind==='checkout'){
        if(find('button,[role="button"],.payment-order-confirm__btn,[data-testid="place-order"]').some(e=>/^(?:place order|下单|提交订单|确认下单)$/i.test(text(e))) ||
           find('.payment-item,.payment-offer,.payment-wallet,.payment-methods,[data-testid="order-item"],[data-testid="line-item"],[data-testid="payment-method"],input[type="radio"],input[autocomplete^="cc-"]').length ||
           /(?:order total|payment method|thanks? for your order|thank you for your (?:order|purchase)|订单总额|订单总计|支付方式|订单完成|感谢您的订单)/i.test(body))return 'UNSAFE';
    }else if(find('#webPurchaseContainer iframe,iframe[src*="/purchase"]').length)return 'CHECKOUT';
    return 'REGION';
})
