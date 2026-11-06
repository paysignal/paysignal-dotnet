var PaySignalAdmin = (function (exports) {
    'use strict';

    /******************************************************************************
    Copyright (c) Microsoft Corporation.

    Permission to use, copy, modify, and/or distribute this software for any
    purpose with or without fee is hereby granted.

    THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH
    REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY
    AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
    INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM
    LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR
    OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR
    PERFORMANCE OF THIS SOFTWARE.
    ***************************************************************************** */
    /* global Reflect, Promise, SuppressedError, Symbol, Iterator */


    function __decorate(decorators, target, key, desc) {
        var c = arguments.length, r = c < 3 ? target : desc === null ? desc = Object.getOwnPropertyDescriptor(target, key) : desc, d;
        if (typeof Reflect === "object" && typeof Reflect.decorate === "function") r = Reflect.decorate(decorators, target, key, desc);
        else for (var i = decorators.length - 1; i >= 0; i--) if (d = decorators[i]) r = (c < 3 ? d(r) : c > 3 ? d(target, key, r) : d(target, key)) || r;
        return c > 3 && r && Object.defineProperty(target, key, r), r;
    }

    function __classPrivateFieldGet(receiver, state, kind, f) {
        if (kind === "a" && !f) throw new TypeError("Private accessor was defined without a getter");
        if (typeof state === "function" ? receiver !== state || !f : !state.has(receiver)) throw new TypeError("Cannot read private member from an object whose class did not declare it");
        return kind === "m" ? f : kind === "a" ? f.call(receiver) : f ? f.value : state.get(receiver);
    }

    function __classPrivateFieldSet(receiver, state, value, kind, f) {
        if (kind === "m") throw new TypeError("Private method is not writable");
        if (kind === "a" && !f) throw new TypeError("Private accessor was defined without a setter");
        if (typeof state === "function" ? receiver !== state || !f : !state.has(receiver)) throw new TypeError("Cannot write private member to an object whose class did not declare it");
        return (kind === "a" ? f.call(receiver, value) : f ? f.value = value : state.set(receiver, value)), value;
    }

    typeof SuppressedError === "function" ? SuppressedError : function (error, suppressed, message) {
        var e = new Error(message);
        return e.name = "SuppressedError", e.error = error, e.suppressed = suppressed, e;
    };

    /**
     * @license
     * Copyright 2019 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    const t$4=globalThis,e$4=t$4.ShadowRoot&&(void 0===t$4.ShadyCSS||t$4.ShadyCSS.nativeShadow)&&"adoptedStyleSheets"in Document.prototype&&"replace"in CSSStyleSheet.prototype,s$3=Symbol(),o$4=new WeakMap;let n$4 = class n{constructor(t,e,o){if(this._$cssResult$=true,o!==s$3)throw Error("CSSResult is not constructable. Use `unsafeCSS` or `css` instead.");this.cssText=t,this.t=e;}get styleSheet(){let t=this.o;const s=this.t;if(e$4&&void 0===t){const e=void 0!==s&&1===s.length;e&&(t=o$4.get(s)),void 0===t&&((this.o=t=new CSSStyleSheet).replaceSync(this.cssText),e&&o$4.set(s,t));}return t}toString(){return this.cssText}};const r$4=t=>new n$4("string"==typeof t?t:t+"",void 0,s$3),S$1=(s,o)=>{if(e$4)s.adoptedStyleSheets=o.map(t=>t instanceof CSSStyleSheet?t:t.styleSheet);else for(const e of o){const o=document.createElement("style"),n=t$4.litNonce;void 0!==n&&o.setAttribute("nonce",n),o.textContent=e.cssText,s.appendChild(o);}},c$3=e$4?t=>t:t=>t instanceof CSSStyleSheet?(t=>{let e="";for(const s of t.cssRules)e+=s.cssText;return r$4(e)})(t):t;

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */const{is:i$4,defineProperty:e$3,getOwnPropertyDescriptor:h$2,getOwnPropertyNames:r$3,getOwnPropertySymbols:o$3,getPrototypeOf:n$3}=Object,a$1=globalThis,c$2=a$1.trustedTypes,l$1=c$2?c$2.emptyScript:"",p$2=a$1.reactiveElementPolyfillSupport,d$1=(t,s)=>t,u$3={toAttribute(t,s){switch(s){case Boolean:t=t?l$1:null;break;case Object:case Array:t=null==t?t:JSON.stringify(t);}return t},fromAttribute(t,s){let i=t;switch(s){case Boolean:i=null!==t;break;case Number:i=null===t?null:Number(t);break;case Object:case Array:try{i=JSON.parse(t);}catch(t){i=null;}}return i}},f$1=(t,s)=>!i$4(t,s),b$1={attribute:true,type:String,converter:u$3,reflect:false,useDefault:false,hasChanged:f$1};Symbol.metadata??=Symbol("metadata"),a$1.litPropertyMetadata??=new WeakMap;let y$1 = class y extends HTMLElement{static addInitializer(t){this._$Ei(),(this.l??=[]).push(t);}static get observedAttributes(){return this.finalize(),this._$Eh&&[...this._$Eh.keys()]}static createProperty(t,s=b$1){if(s.state&&(s.attribute=false),this._$Ei(),this.prototype.hasOwnProperty(t)&&((s=Object.create(s)).wrapped=true),this.elementProperties.set(t,s),!s.noAccessor){const i=Symbol(),h=this.getPropertyDescriptor(t,i,s);void 0!==h&&e$3(this.prototype,t,h);}}static getPropertyDescriptor(t,s,i){const{get:e,set:r}=h$2(this.prototype,t)??{get(){return this[s]},set(t){this[s]=t;}};return {get:e,set(s){const h=e?.call(this);r?.call(this,s),this.requestUpdate(t,h,i);},configurable:true,enumerable:true}}static getPropertyOptions(t){return this.elementProperties.get(t)??b$1}static _$Ei(){if(this.hasOwnProperty(d$1("elementProperties")))return;const t=n$3(this);t.finalize(),void 0!==t.l&&(this.l=[...t.l]),this.elementProperties=new Map(t.elementProperties);}static finalize(){if(this.hasOwnProperty(d$1("finalized")))return;if(this.finalized=true,this._$Ei(),this.hasOwnProperty(d$1("properties"))){const t=this.properties,s=[...r$3(t),...o$3(t)];for(const i of s)this.createProperty(i,t[i]);}const t=this[Symbol.metadata];if(null!==t){const s=litPropertyMetadata.get(t);if(void 0!==s)for(const[t,i]of s)this.elementProperties.set(t,i);}this._$Eh=new Map;for(const[t,s]of this.elementProperties){const i=this._$Eu(t,s);void 0!==i&&this._$Eh.set(i,t);}this.elementStyles=this.finalizeStyles(this.styles);}static finalizeStyles(s){const i=[];if(Array.isArray(s)){const e=new Set(s.flat(1/0).reverse());for(const s of e)i.unshift(c$3(s));}else void 0!==s&&i.push(c$3(s));return i}static _$Eu(t,s){const i=s.attribute;return  false===i?void 0:"string"==typeof i?i:"string"==typeof t?t.toLowerCase():void 0}constructor(){super(),this._$Ep=void 0,this.isUpdatePending=false,this.hasUpdated=false,this._$Em=null,this._$Ev();}_$Ev(){this._$ES=new Promise(t=>this.enableUpdating=t),this._$AL=new Map,this._$E_(),this.requestUpdate(),this.constructor.l?.forEach(t=>t(this));}addController(t){(this._$EO??=new Set).add(t),void 0!==this.renderRoot&&this.isConnected&&t.hostConnected?.();}removeController(t){this._$EO?.delete(t);}_$E_(){const t=new Map,s=this.constructor.elementProperties;for(const i of s.keys())this.hasOwnProperty(i)&&(t.set(i,this[i]),delete this[i]);t.size>0&&(this._$Ep=t);}createRenderRoot(){const t=this.shadowRoot??this.attachShadow(this.constructor.shadowRootOptions);return S$1(t,this.constructor.elementStyles),t}connectedCallback(){this.renderRoot??=this.createRenderRoot(),this.enableUpdating(true),this._$EO?.forEach(t=>t.hostConnected?.());}enableUpdating(t){}disconnectedCallback(){this._$EO?.forEach(t=>t.hostDisconnected?.());}attributeChangedCallback(t,s,i){this._$AK(t,i);}_$ET(t,s){const i=this.constructor.elementProperties.get(t),e=this.constructor._$Eu(t,i);if(void 0!==e&&true===i.reflect){const h=(void 0!==i.converter?.toAttribute?i.converter:u$3).toAttribute(s,i.type);this._$Em=t,null==h?this.removeAttribute(e):this.setAttribute(e,h),this._$Em=null;}}_$AK(t,s){const i=this.constructor,e=i._$Eh.get(t);if(void 0!==e&&this._$Em!==e){const t=i.getPropertyOptions(e),h="function"==typeof t.converter?{fromAttribute:t.converter}:void 0!==t.converter?.fromAttribute?t.converter:u$3;this._$Em=e;const r=h.fromAttribute(s,t.type);this[e]=r??this._$Ej?.get(e)??r,this._$Em=null;}}requestUpdate(t,s,i,e=false,h){if(void 0!==t){const r=this.constructor;if(false===e&&(h=this[t]),i??=r.getPropertyOptions(t),!((i.hasChanged??f$1)(h,s)||i.useDefault&&i.reflect&&h===this._$Ej?.get(t)&&!this.hasAttribute(r._$Eu(t,i))))return;this.C(t,s,i);} false===this.isUpdatePending&&(this._$ES=this._$EP());}C(t,s,{useDefault:i,reflect:e,wrapped:h},r){i&&!(this._$Ej??=new Map).has(t)&&(this._$Ej.set(t,r??s??this[t]),true!==h||void 0!==r)||(this._$AL.has(t)||(this.hasUpdated||i||(s=void 0),this._$AL.set(t,s)),true===e&&this._$Em!==t&&(this._$Eq??=new Set).add(t));}async _$EP(){this.isUpdatePending=true;try{await this._$ES;}catch(t){Promise.reject(t);}const t=this.scheduleUpdate();return null!=t&&await t,!this.isUpdatePending}scheduleUpdate(){return this.performUpdate()}performUpdate(){if(!this.isUpdatePending)return;if(!this.hasUpdated){if(this.renderRoot??=this.createRenderRoot(),this._$Ep){for(const[t,s]of this._$Ep)this[t]=s;this._$Ep=void 0;}const t=this.constructor.elementProperties;if(t.size>0)for(const[s,i]of t){const{wrapped:t}=i,e=this[s];true!==t||this._$AL.has(s)||void 0===e||this.C(s,void 0,i,e);}}let t=false;const s=this._$AL;try{t=this.shouldUpdate(s),t?(this.willUpdate(s),this._$EO?.forEach(t=>t.hostUpdate?.()),this.update(s)):this._$EM();}catch(s){throw t=false,this._$EM(),s}t&&this._$AE(s);}willUpdate(t){}_$AE(t){this._$EO?.forEach(t=>t.hostUpdated?.()),this.hasUpdated||(this.hasUpdated=true,this.firstUpdated(t)),this.updated(t);}_$EM(){this._$AL=new Map,this.isUpdatePending=false;}get updateComplete(){return this.getUpdateComplete()}getUpdateComplete(){return this._$ES}shouldUpdate(t){return  true}update(t){this._$Eq&&=this._$Eq.forEach(t=>this._$ET(t,this[t])),this._$EM();}updated(t){}firstUpdated(t){}};y$1.elementStyles=[],y$1.shadowRootOptions={mode:"open"},y$1[d$1("elementProperties")]=new Map,y$1[d$1("finalized")]=new Map,p$2?.({ReactiveElement:y$1}),(a$1.reactiveElementVersions??=[]).push("2.1.2");

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    const t$3=globalThis,i$3=t=>t,s$2=t$3.trustedTypes,e$2=s$2?s$2.createPolicy("lit-html",{createHTML:t=>t}):void 0,h$1="$lit$",o$2=`lit$${Math.random().toFixed(9).slice(2)}$`,n$2="?"+o$2,r$2=`<${n$2}>`,l=document,c$1=()=>l.createComment(""),a=t=>null===t||"object"!=typeof t&&"function"!=typeof t,u$2=Array.isArray,d=t=>u$2(t)||"function"==typeof t?.[Symbol.iterator],f="[ \t\n\f\r]",v$1=/<(?:(!--|\/[^a-zA-Z])|(\/?[a-zA-Z][^>\s]*)|(\/?$))/g,_=/-->/g,m$1=/>/g,p$1=RegExp(`>|${f}(?:([^\\s"'>=/]+)(${f}*=${f}*(?:[^ \t\n\f\r"'\`<>=]|("|')|))|$)`,"g"),g=/'/g,$=/"/g,y=/^(?:script|style|textarea|title)$/i,x=t=>(i,...s)=>({_$litType$:t,strings:i,values:s}),b=x(1),E=Symbol.for("lit-noChange"),A=Symbol.for("lit-nothing"),C=new WeakMap,P=l.createTreeWalker(l,129);function V(t,i){if(!u$2(t)||!t.hasOwnProperty("raw"))throw Error("invalid template strings array");return void 0!==e$2?e$2.createHTML(i):i}const N=(t,i)=>{const s=t.length-1,e=[];let n,l=2===i?"<svg>":3===i?"<math>":"",c=v$1;for(let i=0;i<s;i++){const s=t[i];let a,u,d=-1,f=0;for(;f<s.length&&(c.lastIndex=f,u=c.exec(s),null!==u);)f=c.lastIndex,c===v$1?"!--"===u[1]?c=_:void 0!==u[1]?c=m$1:void 0!==u[2]?(y.test(u[2])&&(n=RegExp("</"+u[2],"g")),c=p$1):void 0!==u[3]&&(c=p$1):c===p$1?">"===u[0]?(c=n??v$1,d=-1):void 0===u[1]?d=-2:(d=c.lastIndex-u[2].length,a=u[1],c=void 0===u[3]?p$1:'"'===u[3]?$:g):c===$||c===g?c=p$1:c===_||c===m$1?c=v$1:(c=p$1,n=void 0);const x=c===p$1&&t[i+1].startsWith("/>")?" ":"";l+=c===v$1?s+r$2:d>=0?(e.push(a),s.slice(0,d)+h$1+s.slice(d)+o$2+x):s+o$2+(-2===d?i:x);}return [V(t,l+(t[s]||"<?>")+(2===i?"</svg>":3===i?"</math>":"")),e]};class S{constructor({strings:t,_$litType$:i},e){let r;this.parts=[];let l=0,a=0;const u=t.length-1,d=this.parts,[f,v]=N(t,i);if(this.el=S.createElement(f,e),P.currentNode=this.el.content,2===i||3===i){const t=this.el.content.firstChild;t.replaceWith(...t.childNodes);}for(;null!==(r=P.nextNode())&&d.length<u;){if(1===r.nodeType){if(r.hasAttributes())for(const t of r.getAttributeNames())if(t.endsWith(h$1)){const i=v[a++],s=r.getAttribute(t).split(o$2),e=/([.?@])?(.*)/.exec(i);d.push({type:1,index:l,name:e[2],strings:s,ctor:"."===e[1]?I:"?"===e[1]?L:"@"===e[1]?z:H}),r.removeAttribute(t);}else t.startsWith(o$2)&&(d.push({type:6,index:l}),r.removeAttribute(t));if(y.test(r.tagName)){const t=r.textContent.split(o$2),i=t.length-1;if(i>0){r.textContent=s$2?s$2.emptyScript:"";for(let s=0;s<i;s++)r.append(t[s],c$1()),P.nextNode(),d.push({type:2,index:++l});r.append(t[i],c$1());}}}else if(8===r.nodeType)if(r.data===n$2)d.push({type:2,index:l});else {let t=-1;for(;-1!==(t=r.data.indexOf(o$2,t+1));)d.push({type:7,index:l}),t+=o$2.length-1;}l++;}}static createElement(t,i){const s=l.createElement("template");return s.innerHTML=t,s}}function M$1(t,i,s=t,e){if(i===E)return i;let h=void 0!==e?s._$Co?.[e]:s._$Cl;const o=a(i)?void 0:i._$litDirective$;return h?.constructor!==o&&(h?._$AO?.(false),void 0===o?h=void 0:(h=new o(t),h._$AT(t,s,e)),void 0!==e?(s._$Co??=[])[e]=h:s._$Cl=h),void 0!==h&&(i=M$1(t,h._$AS(t,i.values),h,e)),i}class R{constructor(t,i){this._$AV=[],this._$AN=void 0,this._$AD=t,this._$AM=i;}get parentNode(){return this._$AM.parentNode}get _$AU(){return this._$AM._$AU}u(t){const{el:{content:i},parts:s}=this._$AD,e=(t?.creationScope??l).importNode(i,true);P.currentNode=e;let h=P.nextNode(),o=0,n=0,r=s[0];for(;void 0!==r;){if(o===r.index){let i;2===r.type?i=new k(h,h.nextSibling,this,t):1===r.type?i=new r.ctor(h,r.name,r.strings,this,t):6===r.type&&(i=new Z(h,this,t)),this._$AV.push(i),r=s[++n];}o!==r?.index&&(h=P.nextNode(),o++);}return P.currentNode=l,e}p(t){let i=0;for(const s of this._$AV) void 0!==s&&(void 0!==s.strings?(s._$AI(t,s,i),i+=s.strings.length-2):s._$AI(t[i])),i++;}}class k{get _$AU(){return this._$AM?._$AU??this._$Cv}constructor(t,i,s,e){this.type=2,this._$AH=A,this._$AN=void 0,this._$AA=t,this._$AB=i,this._$AM=s,this.options=e,this._$Cv=e?.isConnected??true;}get parentNode(){let t=this._$AA.parentNode;const i=this._$AM;return void 0!==i&&11===t?.nodeType&&(t=i.parentNode),t}get startNode(){return this._$AA}get endNode(){return this._$AB}_$AI(t,i=this){t=M$1(this,t,i),a(t)?t===A||null==t||""===t?(this._$AH!==A&&this._$AR(),this._$AH=A):t!==this._$AH&&t!==E&&this._(t):void 0!==t._$litType$?this.$(t):void 0!==t.nodeType?this.T(t):d(t)?this.k(t):this._(t);}O(t){return this._$AA.parentNode.insertBefore(t,this._$AB)}T(t){this._$AH!==t&&(this._$AR(),this._$AH=this.O(t));}_(t){this._$AH!==A&&a(this._$AH)?this._$AA.nextSibling.data=t:this.T(l.createTextNode(t)),this._$AH=t;}$(t){const{values:i,_$litType$:s}=t,e="number"==typeof s?this._$AC(t):(void 0===s.el&&(s.el=S.createElement(V(s.h,s.h[0]),this.options)),s);if(this._$AH?._$AD===e)this._$AH.p(i);else {const t=new R(e,this),s=t.u(this.options);t.p(i),this.T(s),this._$AH=t;}}_$AC(t){let i=C.get(t.strings);return void 0===i&&C.set(t.strings,i=new S(t)),i}k(t){u$2(this._$AH)||(this._$AH=[],this._$AR());const i=this._$AH;let s,e=0;for(const h of t)e===i.length?i.push(s=new k(this.O(c$1()),this.O(c$1()),this,this.options)):s=i[e],s._$AI(h),e++;e<i.length&&(this._$AR(s&&s._$AB.nextSibling,e),i.length=e);}_$AR(t=this._$AA.nextSibling,s){for(this._$AP?.(false,true,s);t!==this._$AB;){const s=i$3(t).nextSibling;i$3(t).remove(),t=s;}}setConnected(t){ void 0===this._$AM&&(this._$Cv=t,this._$AP?.(t));}}class H{get tagName(){return this.element.tagName}get _$AU(){return this._$AM._$AU}constructor(t,i,s,e,h){this.type=1,this._$AH=A,this._$AN=void 0,this.element=t,this.name=i,this._$AM=e,this.options=h,s.length>2||""!==s[0]||""!==s[1]?(this._$AH=Array(s.length-1).fill(new String),this.strings=s):this._$AH=A;}_$AI(t,i=this,s,e){const h=this.strings;let o=false;if(void 0===h)t=M$1(this,t,i,0),o=!a(t)||t!==this._$AH&&t!==E,o&&(this._$AH=t);else {const e=t;let n,r;for(t=h[0],n=0;n<h.length-1;n++)r=M$1(this,e[s+n],i,n),r===E&&(r=this._$AH[n]),o||=!a(r)||r!==this._$AH[n],r===A?t=A:t!==A&&(t+=(r??"")+h[n+1]),this._$AH[n]=r;}o&&!e&&this.j(t);}j(t){t===A?this.element.removeAttribute(this.name):this.element.setAttribute(this.name,t??"");}}class I extends H{constructor(){super(...arguments),this.type=3;}j(t){this.element[this.name]=t===A?void 0:t;}}class L extends H{constructor(){super(...arguments),this.type=4;}j(t){this.element.toggleAttribute(this.name,!!t&&t!==A);}}class z extends H{constructor(t,i,s,e,h){super(t,i,s,e,h),this.type=5;}_$AI(t,i=this){if((t=M$1(this,t,i,0)??A)===E)return;const s=this._$AH,e=t===A&&s!==A||t.capture!==s.capture||t.once!==s.once||t.passive!==s.passive,h=t!==A&&(s===A||e);e&&this.element.removeEventListener(this.name,this,s),h&&this.element.addEventListener(this.name,this,t),this._$AH=t;}handleEvent(t){"function"==typeof this._$AH?this._$AH.call(this.options?.host??this.element,t):this._$AH.handleEvent(t);}}class Z{constructor(t,i,s){this.element=t,this.type=6,this._$AN=void 0,this._$AM=i,this.options=s;}get _$AU(){return this._$AM._$AU}_$AI(t){M$1(this,t);}}const j={I:k},B=t$3.litHtmlPolyfillSupport;B?.(S,k),(t$3.litHtmlVersions??=[]).push("3.3.3");const D=(t,i,s)=>{const e=s?.renderBefore??i;let h=e._$litPart$;if(void 0===h){const t=s?.renderBefore??null;e._$litPart$=h=new k(i.insertBefore(c$1(),t),t,void 0,s??{});}return h._$AI(t),h};

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */const s$1=globalThis;let i$2 = class i extends y$1{constructor(){super(...arguments),this.renderOptions={host:this},this._$Do=void 0;}createRenderRoot(){const t=super.createRenderRoot();return this.renderOptions.renderBefore??=t.firstChild,t}update(t){const r=this.render();this.hasUpdated||(this.renderOptions.isConnected=this.isConnected),super.update(t),this._$Do=D(r,this.renderRoot,this.renderOptions);}connectedCallback(){super.connectedCallback(),this._$Do?.setConnected(true);}disconnectedCallback(){super.disconnectedCallback(),this._$Do?.setConnected(false);}render(){return E}};i$2._$litElement$=true,i$2["finalized"]=true,s$1.litElementHydrateSupport?.({LitElement:i$2});const o$1=s$1.litElementPolyfillSupport;o$1?.({LitElement:i$2});(s$1.litElementVersions??=[]).push("4.2.2");

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    const t$2=t=>(e,o)=>{ void 0!==o?o.addInitializer(()=>{customElements.define(t,e);}):customElements.define(t,e);};

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */const o={attribute:true,type:String,converter:u$3,reflect:false,hasChanged:f$1},r$1=(t=o,e,r)=>{const{kind:n,metadata:i}=r;let s=globalThis.litPropertyMetadata.get(i);if(void 0===s&&globalThis.litPropertyMetadata.set(i,s=new Map),"setter"===n&&((t=Object.create(t)).wrapped=true),s.set(r.name,t),"accessor"===n){const{name:o}=r;return {set(r){const n=e.get.call(this);e.set.call(this,r),this.requestUpdate(o,n,t,true,r);},init(e){return void 0!==e&&this.C(o,void 0,t,e),e}}}if("setter"===n){const{name:o}=r;return function(r){const n=this[o];e.call(this,r),this.requestUpdate(o,n,t,true,r);}}throw Error("Unsupported decorator location: "+n)};function n$1(t){return (e,o)=>"object"==typeof o?r$1(t,e,o):((t,e,o)=>{const r=e.hasOwnProperty(o);return e.constructor.createProperty(o,t),r?Object.getOwnPropertyDescriptor(e,o):void 0})(t,e,o)}

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */function r(r){return n$1({...r,state:true,attribute:false})}

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    const t$1={ATTRIBUTE:1,CHILD:2},e$1=t=>(...e)=>({_$litDirective$:t,values:e});let i$1 = class i{constructor(t){}get _$AU(){return this._$AM._$AU}_$AT(t,e,i){this._$Ct=t,this._$AM=e,this._$Ci=i;}_$AS(t,e){return this.update(t,e)}update(t,e){return this.render(...e)}};

    /**
     * @license
     * Copyright 2018 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */const e=e$1(class extends i$1{constructor(t){if(super(t),t.type!==t$1.ATTRIBUTE||"class"!==t.name||t.strings?.length>2)throw Error("`classMap()` can only be used in the `class` attribute and must be the only part in the attribute.")}render(t){return " "+Object.keys(t).filter(s=>t[s]).join(" ")+" "}update(s,[i]){if(void 0===this.st){this.st=new Set,void 0!==s.strings&&(this.nt=new Set(s.strings.join(" ").split(/\s/).filter(t=>""!==t)));for(const t in i)i[t]&&!this.nt?.has(t)&&this.st.add(t);return this.render(i)}const r=s.element.classList;for(const t of this.st)t in i||(r.remove(t),this.st.delete(t));for(const t in i){const s=!!i[t];s===this.st.has(t)||this.nt?.has(t)||(s?(r.add(t),this.st.add(t)):(r.remove(t),this.st.delete(t)));}return E}});

    // PaySignal's mark, the same drawing as codesense/logos/dist/paysignal-mark.svg, in its fixed gold
    // whatever the theme: the mark is the one thing that says whose it is. Inlined rather than loaded by
    // URL, so it renders under a strict `default-src 'self'` policy with no img-src exception. Sized by
    // its width and height here; CSS on the svg overrides them where it sits smaller.
    const PAYSIGNAL_MARK = b `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 70 70" width="24" height="24" aria-hidden="true" focusable="false">
    <path fill="#9e8b00" d="M0 3A3 3 0 0 1 3 0L67 0A3 3 0 0 1 70 3L70 67A3 3 0 0 1 67 70L43 70A3 3 0 0 1 40 67L40 63A3 3 0 0 1 43 60L57 60A3 3 0 0 0 60 57L60 13A3 3 0 0 0 57 10L13 10A3 3 0 0 0 10 13L10 67A3 3 0 0 1 7 70L3 70A3 3 0 0 1 0 67ZM20 23A3 3 0 0 1 23 20L47 20A3 3 0 0 1 50 23L50 47A3 3 0 0 1 47 50L33 50A3 3 0 0 0 30 53L30 67A3 3 0 0 1 27 70L23 70A3 3 0 0 1 20 67ZM40 33A3 3 0 0 0 37 30L33 30A3 3 0 0 0 30 33L30 37A3 3 0 0 0 33 40L37 40A3 3 0 0 0 40 37Z"/>
</svg>`;

    // Fetch state shared by the shell and every page: one token in memory, not one per component.
    /** Sent on every call that changes something. The server refuses such a call without it: a page on another
     *  origin cannot send it without the app's CORS permission, so a forged cross-site post never carries it. */
    const ADMIN_HEADER = 'X-PaySignal-Admin';
    class AdminApi {
        constructor() {
            this._root = '';
            this._tokenUrl = '';
            this._tokenField = 'accessToken';
            this._token = null;
            this._appRoot = '/';
        }
        /** The area's root comes from the page's <base href>, which the server fills in with
         *  {path base}/{prefix}/admin/ — not from searching the address for "/admin", which a prefix could
         *  contain. The app's root is its path base, "/" without one. The token settings are AddAdmin's
         *  TokenFrom, empty when the app named none. */
        init(tokenUrl, tokenField, appRoot) {
            this._root = new URL(document.baseURI).pathname.replace(/\/+$/, '');
            this._appRoot = appRoot || '/';
            this._tokenUrl = tokenUrl;
            this._tokenField = tokenField || 'accessToken';
        }
        /** {path base}/{prefix}/admin, with no trailing slash. */
        get root() {
            return this._root;
        }
        /** Where the app itself starts: its path base, with a trailing slash. */
        get appRoot() {
            return this._appRoot;
        }
        /** POSTs to the app's refresh URL with the page's cookies and keeps the token from the answer.
         *  True with nothing to do when the app named no URL: it signs in with cookies, which reach the
         *  API on their own, or the area needs no sign-in at all. */
        async refresh() {
            if (!this._tokenUrl)
                return true;
            try {
                const res = await fetch(this._tokenUrl, { method: 'POST', credentials: 'same-origin' });
                if (!res.ok)
                    return false;
                const body = await res.json();
                const token = body[this._tokenField];
                if (typeof token !== 'string' || token === '')
                    return false;
                this._token = token;
                return true;
            }
            catch {
                return false;
            }
        }
        /** A GET against the area's API. On a 401, with a refresh URL, it refreshes once and retries: an
         *  access token expiring mid-visit should not end it, only a session that no longer refreshes.
         *  A network failure reports as status 0. */
        async getJson(path) {
            return this._fetchJson(() => fetch(`${this._root}/api/${path}`, { headers: this._authHeaders() }));
        }
        /** A POST with a JSON body, the same token handling as {@link getJson}, and the admin header. */
        async postJson(path, body) {
            return this._fetchJson(() => fetch(`${this._root}/api/${path}`, {
                method: 'POST',
                headers: { ...this._authHeaders(), 'Content-Type': 'application/json', [ADMIN_HEADER]: '1' },
                body: JSON.stringify(body),
            }));
        }
        _authHeaders() {
            return this._token ? { Authorization: `Bearer ${this._token}` } : {};
        }
        async _fetchJson(attempt) {
            try {
                let res = await attempt();
                if (res.status === 401 && this._tokenUrl && await this.refresh())
                    res = await attempt();
                if (!res.ok)
                    return { ok: false, status: res.status };
                return { ok: true, data: await res.json() };
            }
            catch {
                return { ok: false, status: 0 };
            }
        }
    }
    const adminApi = new AdminApi();

    /** The path below the area's root, as a route. Anything unknown, the root itself included, is Pulse:
     *  the server answers every path below the root with this same page, so there is no dead end to send it
     *  to. */
    function parseRoute() {
        const root = adminApi.root;
        const rest = location.pathname.startsWith(root) ? location.pathname.slice(root.length) : '';
        const first = rest.replace(/^\/+/, '').split('/')[0];
        if (first === 'deliveries')
            return { page: 'deliveries' };
        if (first === 'reconciliation')
            return { page: 'reconciliation' };
        if (first === 'setup')
            return { page: 'setup' };
        if (first === 'test-events')
            return { page: 'test-events' };
        return { page: 'pulse' };
    }
    /** Moves to a path below the area's root, and fires popstate so the shell renders it. */
    function adminNavigate(path) {
        history.pushState({}, '', `${adminApi.root}${path}`);
        window.dispatchEvent(new PopStateEvent('popstate'));
    }

    /**
     * @license
     * Copyright 2020 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */const {I:t}=j,i=o=>o,s=()=>document.createComment(""),v=(o,n,e)=>{const l=o._$AA.parentNode,d=void 0===n?o._$AB:n._$AA;if(void 0===e){const i=l.insertBefore(s(),d),n=l.insertBefore(s(),d);e=new t(i,n,o,o.options);}else {const t=e._$AB.nextSibling,n=e._$AM,c=n!==o;if(c){let t;e._$AQ?.(o),e._$AM=o,void 0!==e._$AP&&(t=o._$AU)!==n._$AU&&e._$AP(t);}if(t!==d||c){let o=e._$AA;for(;o!==t;){const t=i(o).nextSibling;i(l).insertBefore(o,d),o=t;}}}return e},u$1=(o,t,i=o)=>(o._$AI(t,i),o),m={},p=(o,t=m)=>o._$AH=t,M=o=>o._$AH,h=o=>{o._$AR(),o._$AA.remove();};

    /**
     * @license
     * Copyright 2017 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    const u=(e,s,t)=>{const r=new Map;for(let l=s;l<=t;l++)r.set(e[l],l);return r},c=e$1(class extends i$1{constructor(e){if(super(e),e.type!==t$1.CHILD)throw Error("repeat() can only be used in text expressions")}dt(e,s,t){let r;void 0===t?t=s:void 0!==s&&(r=s);const l=[],o=[];let i=0;for(const s of e)l[i]=r?r(s,i):i,o[i]=t(s,i),i++;return {values:o,keys:l}}render(e,s,t){return this.dt(e,s,t).values}update(s,[t,r,c]){const d=M(s),{values:p$1,keys:a}=this.dt(t,r,c);if(!Array.isArray(d))return this.ut=a,p$1;const h$1=this.ut??=[],v$1=[];let m,y,x=0,j=d.length-1,k=0,w=p$1.length-1;for(;x<=j&&k<=w;)if(null===d[x])x++;else if(null===d[j])j--;else if(h$1[x]===a[k])v$1[k]=u$1(d[x],p$1[k]),x++,k++;else if(h$1[j]===a[w])v$1[w]=u$1(d[j],p$1[w]),j--,w--;else if(h$1[x]===a[w])v$1[w]=u$1(d[x],p$1[w]),v(s,v$1[w+1],d[x]),x++,w--;else if(h$1[j]===a[k])v$1[k]=u$1(d[j],p$1[k]),v(s,d[x],d[j]),j--,k++;else if(void 0===m&&(m=u(a,k,w),y=u(h$1,x,j)),m.has(h$1[x]))if(m.has(h$1[j])){const e=y.get(a[k]),t=void 0!==e?d[e]:null;if(null===t){const e=v(s,d[x]);u$1(e,p$1[k]),v$1[k]=e;}else v$1[k]=u$1(t,p$1[k]),v(s,d[x],t),d[e]=null;k++;}else h(d[j]),j--;else h(d[x]),x++;for(;k<=w;){const e=v(s,v$1[w+1]);u$1(e,p$1[k]),v$1[k++]=e;}for(;x<=j;){const e=d[x++];null!==e&&h(e);}return this.ut=a,p(s,v$1),E}});

    /**
     * @license
     * Copyright 2021 Google LLC
     * SPDX-License-Identifier: BSD-3-Clause
     */
    function n(n,r,t){return n?r(n):t?.(n)}

    // The Deliveries page's one filter, as it sits in the page's address and in the API's query: the same
    // parameter names in both, so a filtered view is a link that can be shared or reloaded.
    /** The kinds in the order the page offers them, with the words it shows. */
    const FILTER_KINDS = [
        { kind: 'subscription', label: 'Subscription', placeholder: 'sub_…' },
        { kind: 'transaction', label: 'Transaction', placeholder: 'txn_…' },
        { kind: 'customer', label: 'Customer', placeholder: 'ctm_…' },
        { kind: 'event', label: 'Event', placeholder: 'evt_…' },
        { kind: 'link', label: 'Linked record', placeholder: 'Type, such as license' },
    ];
    /** A link type as the server takes it: a letter, then letters, digits, "-" or "_", lowercase, 32 at most. */
    const LINK_TYPE_PATTERN = '[a-z][a-z0-9_\\-]{0,31}';
    const ID_KINDS = ['subscription', 'transaction', 'customer', 'event'];
    /** The filter an address names, or undefined for none. The first one wins if it names several; the
     *  server would refuse the combination, and the page never builds one. */
    function readFilter(params) {
        const linkType = params.get('linkType')?.trim();
        if (linkType) {
            const linkId = params.get('linkId')?.trim();
            return linkId ? { kind: 'link', value: linkType, linkId } : { kind: 'link', value: linkType };
        }
        const provider = params.get('provider')?.trim();
        for (const kind of ID_KINDS) {
            const value = params.get(kind)?.trim();
            if (value)
                return provider ? { kind, value, provider } : { kind, value };
        }
        return undefined;
    }
    /** The query string for a filter, without the "?"; empty for none. */
    function filterQuery(filter) {
        if (!filter)
            return '';
        const params = new URLSearchParams();
        if (filter.kind === 'link') {
            params.set('linkType', filter.value);
            if (filter.linkId)
                params.set('linkId', filter.linkId);
        }
        else {
            params.set(filter.kind, filter.value);
            if (filter.provider)
                params.set('provider', filter.provider);
        }
        return params.toString();
    }
    /** Words for what a filter shows, such as "subscription sub_1" or "every license". */
    function describeFilter(filter) {
        if (filter.kind === 'link')
            return filter.linkId ? `${filter.value} ${filter.linkId}` : `every ${filter.value}`;
        return `${filter.kind} ${filter.value}`;
    }
    function sameFilter(a, b) {
        return filterQuery(a) === filterQuery(b);
    }

    // What the Deliveries API sends, and the words the page shows for it. Kept apart from the element so the
    // wording can be tested without a browser.
    const OUTCOMES = {
        'accepted': { label: 'Accepted', tone: 'ok' },
        'ignored': { label: 'Ignored', tone: 'muted' },
        'rejected': { label: 'Rejected', tone: 'danger' },
        'unknown-provider': { label: 'Unknown provider', tone: 'danger' },
        'handler-failed': { label: 'Handler failed', tone: 'danger' },
    };
    function outcomeLabel(outcome) {
        return OUTCOMES[outcome]?.label ?? outcome;
    }
    function outcomeTone(outcome) {
        return OUTCOMES[outcome]?.tone ?? 'muted';
    }
    const REJECTIONS = {
        'secret-not-configured': 'No webhook secret is configured',
        'no-signature': 'No signature',
        'malformed': 'Malformed signature',
        'stale': 'Stale timestamp',
        'mismatch': 'Signature mismatch (wrong secret)',
    };
    function rejectionLabel(rejection) {
        return REJECTIONS[rejection] ?? rejection;
    }
    /** "2 ran", "1 of 2 failed", or empty when none ran. */
    function handlersSummary(handlers) {
        if (handlers.length === 0)
            return '';
        const failed = handlers.filter(h => !h.succeeded).length;
        return failed === 0 ? `${handlers.length} ran` : `${failed} of ${handlers.length} failed`;
    }
    /** How long after the provider says the event happened it arrived: "4 s", "12 min", "3 h 5 min", "2 d". */
    function lagText(occurredAt, receivedAt) {
        const ms = new Date(receivedAt).getTime() - new Date(occurredAt).getTime();
        if (Number.isNaN(ms))
            return '';
        // The provider's clock ahead of the app's: worth saying, since it is what makes signatures go stale.
        if (ms < 0)
            return 'before it happened, by the clocks (skew)';
        const seconds = Math.round(ms / 1000);
        if (seconds < 1)
            return 'under a second';
        if (seconds < 60)
            return `${seconds} s`;
        const minutes = Math.floor(seconds / 60);
        if (minutes < 60)
            return `${minutes} min`;
        const hours = Math.floor(minutes / 60);
        if (hours < 24)
            return minutes % 60 === 0 ? `${hours} h` : `${hours} h ${minutes % 60} min`;
        return `${Math.floor(hours / 24)} d`;
    }
    /** The reader's own local time, with its zone named, so it can be set beside Pulse's UTC days or a
     *  colleague's screen in another zone. */
    function formatTime(iso) {
        const date = new Date(iso);
        return Number.isNaN(date.getTime()) ? iso : date.toLocaleString(undefined, { timeZoneName: 'short' });
    }

    var _PaySignalDeliveriesPage__load_accessor_storage, _PaySignalDeliveriesPage__entries_accessor_storage, _PaySignalDeliveriesPage__next_accessor_storage, _PaySignalDeliveriesPage__pageIndex_accessor_storage, _PaySignalDeliveriesPage__filter_accessor_storage, _PaySignalDeliveriesPage__open_accessor_storage, _PaySignalDeliveriesPage__formKind_accessor_storage, _PaySignalDeliveriesPage__formValue_accessor_storage, _PaySignalDeliveriesPage__formLinkId_accessor_storage;
    /** The delivery log, newest first, 25 a page, narrowed by one filter kept in the page's address. */
    let PaySignalDeliveriesPage = class PaySignalDeliveriesPage extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalDeliveriesPage__load_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalDeliveriesPage__entries_accessor_storage.set(this, []);
            _PaySignalDeliveriesPage__next_accessor_storage.set(this, null);
            _PaySignalDeliveriesPage__pageIndex_accessor_storage.set(this, 0);
            _PaySignalDeliveriesPage__filter_accessor_storage.set(this, undefined);
            _PaySignalDeliveriesPage__open_accessor_storage.set(this, new Set());
            _PaySignalDeliveriesPage__formKind_accessor_storage.set(this, 'subscription');
            _PaySignalDeliveriesPage__formValue_accessor_storage.set(this, '');
            _PaySignalDeliveriesPage__formLinkId_accessor_storage.set(this, '');
            // The cursor that reached each page so far, so Previous can go back through cursors that only
            // point forward. Index 0 is always the first page's null.
            this._cursors = [null];
            // Counts the requests made, so only the latest one's answer is shown. The form and the pager stay
            // usable while a page loads: a slow answer for an earlier filter or page could otherwise arrive last
            // and show its rows under the newer one.
            this._latestRequest = 0;
            this._onPopState = () => { this._applyAddress(); };
        }
        get _load() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__load_accessor_storage, "f"); }
        set _load(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__load_accessor_storage, value, "f"); }
        get _entries() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__entries_accessor_storage, "f"); }
        set _entries(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__entries_accessor_storage, value, "f"); }
        get _next() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__next_accessor_storage, "f"); }
        set _next(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__next_accessor_storage, value, "f"); }
        get _pageIndex() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__pageIndex_accessor_storage, "f"); }
        set _pageIndex(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__pageIndex_accessor_storage, value, "f"); }
        get _filter() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__filter_accessor_storage, "f"); }
        set _filter(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__filter_accessor_storage, value, "f"); }
        get _open() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__open_accessor_storage, "f"); }
        set _open(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__open_accessor_storage, value, "f"); }
        // The form's own values, apart from the applied filter until it is submitted.
        get _formKind() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__formKind_accessor_storage, "f"); }
        set _formKind(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__formKind_accessor_storage, value, "f"); }
        get _formValue() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__formValue_accessor_storage, "f"); }
        set _formValue(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__formValue_accessor_storage, value, "f"); }
        get _formLinkId() { return __classPrivateFieldGet(this, _PaySignalDeliveriesPage__formLinkId_accessor_storage, "f"); }
        set _formLinkId(value) { __classPrivateFieldSet(this, _PaySignalDeliveriesPage__formLinkId_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            window.addEventListener('popstate', this._onPopState);
            this._applyAddress(true);
        }
        disconnectedCallback() {
            super.disconnectedCallback();
            window.removeEventListener('popstate', this._onPopState);
            this._latestRequest++; // Whatever is still on its way is no longer wanted.
        }
        /** Takes the filter from the address and starts over from the first page when it changed. The back
         *  button and the sidebar link both come through here. */
        _applyAddress(force = false) {
            const filter = readFilter(new URLSearchParams(location.search));
            if (!force && sameFilter(filter, this._filter))
                return;
            this._filter = filter;
            this._formKind = filter?.kind ?? this._formKind;
            this._formValue = filter?.value ?? '';
            this._formLinkId = filter?.linkId ?? '';
            this._cursors = [null];
            this._pageIndex = 0;
            this._open = new Set();
            void this._fetch(null);
        }
        async _fetch(cursor) {
            const request = ++this._latestRequest;
            this._load = { kind: 'loading' };
            const params = new URLSearchParams(filterQuery(this._filter));
            if (cursor)
                params.set('cursor', cursor);
            const query = params.toString();
            const result = await adminApi.getJson(`deliveries${query ? `?${query}` : ''}`);
            if (request !== this._latestRequest)
                return;
            if (!result.ok) {
                this._entries = [];
                this._next = null;
                this._load = result.status === 404 ? { kind: 'log-off' }
                    : result.status === 400 ? { kind: 'bad-filter' }
                        : { kind: 'error', status: result.status };
                return;
            }
            this._entries = result.data.entries;
            this._next = result.data.next;
            this._load = { kind: 'loaded' };
        }
        // ── Actions ──────────────────────────────────────────────────────────────────────────────────────
        /** Filters by pushing an address, so the filtered view can be reloaded, shared and gone back from. */
        _filterBy(filter) {
            const query = filterQuery(filter);
            adminNavigate(`/deliveries${query ? `?${query}` : ''}`);
        }
        _onSubmit(e) {
            e.preventDefault();
            const value = this._formValue.trim();
            if (!value)
                return;
            const linkId = this._formLinkId.trim();
            this._filterBy(this._formKind === 'link' && linkId
                ? { kind: 'link', value, linkId }
                : { kind: this._formKind, value });
        }
        _clear() {
            this._filterBy(undefined);
        }
        _onKindChange(e) {
            this._formKind = e.target.value;
        }
        _onValueInput(e) {
            this._formValue = e.target.value;
        }
        _onLinkIdInput(e) {
            this._formLinkId = e.target.value;
        }
        _nextPage() {
            if (this._next === null)
                return;
            this._cursors.push(this._next);
            this._pageIndex++;
            this._open = new Set();
            void this._fetch(this._next);
        }
        _previousPage() {
            if (this._pageIndex === 0)
                return;
            this._pageIndex--;
            this._cursors.length = this._pageIndex + 1;
            this._open = new Set();
            void this._fetch(this._cursors[this._pageIndex]);
        }
        _toggle(id) {
            const open = new Set(this._open);
            if (!open.delete(id))
                open.add(id);
            this._open = open;
        }
        /** Enter or Space on the row itself opens it; on a button inside it, the button acts instead. */
        _onRowKey(e, id) {
            if (e.target !== e.currentTarget || (e.key !== 'Enter' && e.key !== ' '))
                return;
            e.preventDefault();
            this._toggle(id);
        }
        // ── Rendering ────────────────────────────────────────────────────────────────────────────────────
        render() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="rl-column rl-gap-s">
                    <h1>Deliveries</h1>
                    <p class="admin-lede">
                        Every webhook delivery attempt, newest first. A failed attempt and its retry are two rows;
                        filter by the event to see them together.
                    </p>
                </div>
                ${this._form()}
                ${this._body()}
            </div>
        `;
        }
        _form() {
            const kind = FILTER_KINDS.find(k => k.kind === this._formKind) ?? FILTER_KINDS[0];
            const isLink = this._formKind === 'link';
            return b `
            <div class="rl-column rl-gap-s">
                <form class="admin-filter rl-row rl-gap-s" @submit=${this._onSubmit}>
                    <select aria-label="Filter by" .value=${this._formKind} @change=${this._onKindChange}>
                        ${FILTER_KINDS.map(k => b `
                            <option value=${k.kind} ?selected=${k.kind === this._formKind}>${k.label}</option>
                        `)}
                    </select>
                    <input
                        type="text"
                        required
                        aria-label=${isLink ? 'Link type' : kind.label}
                        placeholder=${kind.placeholder}
                        pattern=${isLink ? LINK_TYPE_PATTERN : A}
                        title=${isLink ? 'A lowercase type, such as license' : A}
                        .value=${this._formValue}
                        @input=${this._onValueInput} />
                    ${n(isLink, () => b `
                        <input
                            type="text"
                            aria-label="Record id"
                            placeholder="Id (optional)"
                            .value=${this._formLinkId}
                            @input=${this._onLinkIdInput} />
                    `)}
                    <button type="submit">Filter</button>
                    ${n(this._filter, () => b `
                        <button type="button" @click=${this._clear}>Clear</button>
                    `)}
                </form>
                ${n(this._filter, filter => b `
                    <p class="admin-filter-note">Showing deliveries for <strong>${describeFilter(filter)}</strong>.</p>
                `)}
            </div>
        `;
        }
        _body() {
            const load = this._load;
            switch (load.kind) {
                case 'loading':
                    return b `<p>Loading…</p>`;
                case 'log-off':
                    return b `
                    <div class="admin-notice rl-column rl-gap-s">
                        <strong>The delivery log is off.</strong>
                        <span>
                            Deliveries are listed once the app names a store for them in <code>AddAdmin</code>,
                            such as <code>.UseDynamoDb("webhook-log")</code> from the PaySignal.DynamoDb package.
                        </span>
                    </div>
                `;
                case 'bad-filter':
                    return b `<p role="alert">The filter in the address is not one the log can answer. Clear it and pick one again.</p>`;
                case 'error':
                    return b `<p role="alert">Could not load the deliveries${load.status ? ` (${load.status})` : ''}. Try again shortly.</p>`;
                case 'loaded':
                    return this._entries.length === 0 && this._pageIndex === 0
                        ? b `<p class="admin-muted">${this._filter ? 'No deliveries match.' : 'No deliveries yet.'}</p>`
                        : this._table();
            }
        }
        _table() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="admin-table-wrap">
                    <table class="admin-table">
                        <thead>
                            <tr>
                                <th>Received</th>
                                <th>Outcome</th>
                                <th>Event</th>
                                <th>Signal</th>
                                <th>Handlers</th>
                                <th>Linked</th>
                            </tr>
                        </thead>
                        <tbody>
                            ${c(this._entries, entry => entry.id, entry => this._row(entry))}
                        </tbody>
                    </table>
                </div>
                <div class="admin-pagination rl-row rl-gap-s">
                    <button type="button" ?disabled=${this._pageIndex === 0} @click=${this._previousPage}>Previous</button>
                    <button type="button" ?disabled=${this._next === null} @click=${this._nextPage}>Next</button>
                </div>
            </div>
        `;
        }
        _row(entry) {
            const open = this._open.has(entry.id);
            return b `
            <tr class=${e({ 'admin-table__row': true, 'admin-table__row--open': open })}
                tabindex="0"
                aria-expanded=${open ? 'true' : 'false'}
                @click=${() => this._toggle(entry.id)}
                @keydown=${(e) => this._onRowKey(e, entry.id)}>
                <td class="rl-text-nowrap" title=${entry.receivedAt}>${formatTime(entry.receivedAt)}</td>
                <td>${this._badge(entry)}</td>
                <td>${this._eventCell(entry)}</td>
                <td>${entry.signal ?? b `<span class="admin-muted">—</span>`}</td>
                <td>${this._handlersCell(entry)}</td>
                <td>${this._linksCell(entry.links)}</td>
            </tr>
            ${n(open, () => b `
                <tr class="admin-deliveries__detail">
                    <td colspan="6">${this._detail(entry)}</td>
                </tr>
            `)}
        `;
        }
        _badge(entry) {
            return b `<span class="admin-badge admin-badge--${outcomeTone(entry.outcome)}">${outcomeLabel(entry.outcome)}</span>`;
        }
        _eventCell(entry) {
            if (entry.outcome === 'unknown-provider')
                return b `<span class="admin-danger">No provider named “${entry.provider}”</span>`;
            if (entry.rejection)
                return b `<span class="admin-danger">${rejectionLabel(entry.rejection)}</span>`;
            return b `
            <div class="rl-column">
                <span>${entry.eventType ?? '—'}</span>
                ${n(entry.eventId, id => b `<span class="admin-mono admin-muted">${id}</span>`)}
            </div>
        `;
        }
        _handlersCell(entry) {
            const summary = handlersSummary(entry.handlers);
            if (!summary)
                return b `<span class="admin-muted">—</span>`;
            return entry.handlers.some(h => !h.succeeded)
                ? b `<span class="admin-danger">${summary}</span>`
                : b `${summary}`;
        }
        _linksCell(links) {
            if (links.length === 0)
                return b `<span class="admin-muted">—</span>`;
            return b `
            <div class="rl-row rl-gap-xs">
                ${links.map(link => b `
                    <button type="button" class="admin-chip" title="Show every delivery for ${link.type} ${link.id}"
                        @click=${(e) => this._filterByLink(e, link)}>
                        ${link.type} <span class="admin-mono">${link.id}</span>
                    </button>
                `)}
            </div>
        `;
        }
        _filterByLink(e, link) {
            e.stopPropagation();
            this._filterBy({ kind: 'link', value: link.type, linkId: link.id });
        }
        _filterById(e, kind, value, provider) {
            e.stopPropagation();
            this._filterBy({ kind, value, provider });
        }
        // ── The opened row ───────────────────────────────────────────────────────────────────────────────
        _detail(entry) {
            const refs = entry.refs;
            return b `
            <dl class="admin-detail rl-column rl-gap-s">
                ${this._field('Provider', b `${entry.provider}`)}
                ${n(entry.eventId, id => this._field('Event', b `
                    ${this._idButton('event', id, entry.provider)}
                    ${entry.eventType ? b `<span class="admin-muted"> · ${entry.eventType}</span>` : A}
                `))}
                ${n(entry.occurredAt, occurredAt => this._field('Occurred', b `
                    ${formatTime(occurredAt)}
                    <span class="admin-muted"> · arrived after ${lagText(occurredAt, entry.receivedAt)}</span>
                `))}
                ${n(refs?.transactionId, id => this._field('Transaction', this._idButton('transaction', id, entry.provider)))}
                ${n(refs?.subscriptionId, id => this._field('Subscription', this._idButton('subscription', id, entry.provider)))}
                ${n(refs?.customerId, id => this._field('Customer', this._idButton('customer', id, entry.provider)))}
                ${n(refs?.adjustmentId, id => this._field('Adjustment', b `<span class="admin-mono">${id}</span>`))}
                ${n(entry.rejection, rejection => this._field('Rejected', b `<span class="admin-danger">${rejectionLabel(rejection)}</span>`))}
                ${n(entry.detail, detail => this._field('Detail', b `${detail}`))}
                ${n(entry.handlers.length > 0, () => this._field('Handlers', b `
                    <ul class="admin-detail__list rl-column rl-gap-xs">
                        ${entry.handlers.map(h => b `
                            <li>
                                <span class="admin-mono">${h.handler}</span>
                                ${h.succeeded
            ? b `<span class="admin-muted"> · ran</span>`
            : b `<span class="admin-danger"> · failed${h.error ? b ` (<span class="admin-mono">${h.error}</span>)` : A}</span>`}
                            </li>
                        `)}
                    </ul>
                `))}
                ${n(entry.links.length > 0, () => this._field('Linked', b `
                    <ul class="admin-detail__list rl-column rl-gap-xs">
                        ${entry.links.map(link => b `
                            <li class="rl-row rl-gap-s">
                                <button type="button" class="admin-chip" @click=${(e) => this._filterByLink(e, link)}>
                                    ${link.type} <span class="admin-mono">${link.id}</span>
                                </button>
                                ${n(link.url, url => b `
                                    <a href=${url} target="_blank" rel="noopener noreferrer" @click=${(e) => e.stopPropagation()}>Open in the app ↗</a>
                                `)}
                            </li>
                        `)}
                    </ul>
                `))}
                ${this._field('Entry', b `<span class="admin-mono admin-muted">${entry.id}</span>`)}
            </dl>
        `;
        }
        _field(label, value) {
            return b `
            <div class="rl-row rl-gap-m">
                <dt class="admin-detail__label">${label}</dt>
                <dd class="rl-width-fill">${value}</dd>
            </div>
        `;
        }
        /** An id from a row filters under that row's provider: the id is that provider's own. */
        _idButton(kind, id, provider) {
            return b `
            <button type="button" class="admin-idlink admin-mono" title="Show every delivery for this ${kind}"
                @click=${(e) => this._filterById(e, kind, id, provider)}>${id}</button>
        `;
        }
    };
    _PaySignalDeliveriesPage__load_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__entries_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__next_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__pageIndex_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__filter_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__open_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__formKind_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__formValue_accessor_storage = new WeakMap();
    _PaySignalDeliveriesPage__formLinkId_accessor_storage = new WeakMap();
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_load", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_entries", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_next", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_pageIndex", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_filter", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_open", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_formKind", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_formValue", null);
    __decorate([
        r()
    ], PaySignalDeliveriesPage.prototype, "_formLinkId", null);
    PaySignalDeliveriesPage = __decorate([
        t$2('paysignal-deliveries-page')
    ], PaySignalDeliveriesPage);

    // What the Pulse API sends, and the words the page shows for it.
    const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
    /** "Mon 22", read from the date's own digits rather than a parsed Date, so no local timezone can shift it a day. */
    function dayLabel(date) {
        const [year, month, day] = date.split('-').map(Number);
        if (!year || !month || !day)
            return date;
        return `${WEEKDAYS[new Date(Date.UTC(year, month - 1, day)).getUTCDay()]} ${day}`;
    }
    /** "4 s", "12 min", "3 h 5 min", "2 d" — the same buckets Deliveries uses for arrival lag. */
    function durationText(totalSeconds) {
        const seconds = Math.round(Math.max(0, totalSeconds));
        if (seconds < 1)
            return 'under a second';
        if (seconds < 60)
            return `${seconds} s`;
        const minutes = Math.floor(seconds / 60);
        if (minutes < 60)
            return `${minutes} min`;
        const hours = Math.floor(minutes / 60);
        if (hours < 24)
            return minutes % 60 === 0 ? `${hours} h` : `${hours} h ${minutes % 60} min`;
        return `${Math.floor(hours / 24)} d`;
    }
    function sinceText(iso, now = Date.now()) {
        const ms = now - new Date(iso).getTime();
        return Number.isNaN(ms) ? '' : `${durationText(ms / 1000)} ago`;
    }
    /** A day's counts, for a bar's tooltip: "2026-09-28 UTC: 5 — 3 accepted, 2 ignored", or "no deliveries".
     *  The server counts by UTC day, which is not the reader's own day everywhere. */
    function dayDetail(day) {
        if (day.total === 0)
            return `${day.date} UTC: no deliveries`;
        const byOutcome = Object.entries(day.byOutcome).map(([outcome, count]) => `${count} ${outcome}`).join(', ');
        return `${day.date} UTC: ${day.total} — ${byOutcome}`;
    }
    /** "4 s typically, 95% within 2 min": the median and the 95th percentile. */
    function lagSummary(lag) {
        return `${durationText(lag.medianSeconds)} typically, 95% within ${durationText(lag.p95Seconds)}`;
    }

    var _PaySignalPulsePage__load_accessor_storage, _PaySignalPulsePage__report_accessor_storage;
    // The tallest bar a day's total can draw, in pixels; every other bar is scaled against the window's own
    // busiest day, so a quiet log's small counts still read as a shape rather than a flat line.
    const MAX_BAR_HEIGHT = 84;
    /** Counts, not money — Paddle's own dashboard already shows revenue. Deliveries per day over two weeks, by outcome and signal, and how long since the last one arrived. */
    let PaySignalPulsePage = class PaySignalPulsePage extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalPulsePage__load_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalPulsePage__report_accessor_storage.set(this, null);
        }
        get _load() { return __classPrivateFieldGet(this, _PaySignalPulsePage__load_accessor_storage, "f"); }
        set _load(value) { __classPrivateFieldSet(this, _PaySignalPulsePage__load_accessor_storage, value, "f"); }
        get _report() { return __classPrivateFieldGet(this, _PaySignalPulsePage__report_accessor_storage, "f"); }
        set _report(value) { __classPrivateFieldSet(this, _PaySignalPulsePage__report_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            void this._fetch();
        }
        async _fetch() {
            const result = await adminApi.getJson('pulse');
            if (!result.ok) {
                this._load = result.status === 404 ? { kind: 'log-off' } : { kind: 'error', status: result.status };
                return;
            }
            this._report = result.data;
            this._load = { kind: 'loaded' };
        }
        render() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="rl-column rl-gap-s">
                    <h1>Pulse</h1>
                    <p class="admin-lede">
                        Deliveries over the last two weeks: counts only, never money — the provider's own dashboard
                        already shows revenue.
                    </p>
                </div>
                ${this._body()}
            </div>
        `;
        }
        _body() {
            const load = this._load;
            switch (load.kind) {
                case 'loading':
                    return b `<p>Loading…</p>`;
                case 'log-off':
                    return b `
                    <div class="admin-notice rl-column rl-gap-s">
                        <strong>The delivery log is off.</strong>
                        <span>Pulse reads the log for its counts, so it needs one — see Deliveries.</span>
                    </div>
                `;
                case 'error':
                    return b `<p role="alert">Could not load Pulse${load.status ? ` (${load.status})` : ''}. Try again shortly.</p>`;
                case 'loaded':
                    return this._loaded(this._report);
            }
        }
        _loaded(report) {
            return b `
            <div class="rl-column rl-gap-l">
                <dl class="admin-detail rl-column rl-gap-s">
                    <div class="rl-row rl-gap-m">
                        <dt class="admin-detail__label">Last delivery</dt>
                        <dd class="rl-width-fill">${report.lastDeliveryAt ? sinceText(report.lastDeliveryAt) : b `<span class="admin-muted">Never</span>`}</dd>
                    </div>
                    ${report.lag ? b `
                        <div class="rl-row rl-gap-m">
                            <dt class="admin-detail__label">Arrival lag</dt>
                            <dd class="rl-width-fill">
                                ${lagSummary(report.lag)}
                                <span class="admin-muted"> · over ${report.lag.count} ${report.lag.count === 1 ? 'event' : 'events'}, each by its first attempt</span>
                            </dd>
                        </div>
                    ` : A}
                </dl>
                ${this._chart(report.days)}
                <p class="admin-muted">Days run midnight to midnight UTC.</p>
                ${report.truncated ? b `
                    <p class="admin-muted">The log held more than this page reads in one pass; the counts above are a lower bound.</p>
                ` : A}
            </div>
        `;
        }
        _chart(days) {
            const max = Math.max(1, ...days.map(d => d.total));
            return b `
            <div class="admin-pulse-chart rl-nowrap-scroll rl-gap-xs rl-align-end" role="img" aria-label="Deliveries per UTC day">
                ${days.map(day => b `
                    <div class="admin-pulse-col rl-column rl-gap-xs rl-align-center" title=${dayDetail(day)}>
                        <span class="admin-pulse-col__count admin-muted">${day.total || ''}</span>
                        ${this._bar(day.total, max)}
                        <span class="admin-pulse-col__label admin-muted">${dayLabel(day.date)}</span>
                    </div>
                `)}
            </div>
        `;
        }
        /**
         * The bar's height is data, set as SVG geometry (an ordinary attribute), not a "style" attribute:
         * the area's Content-Security-Policy carries no style-src exception, so an inline style is silently
         * dropped rather than drawn.
         */
        _bar(total, max) {
            const height = Math.round((total / max) * MAX_BAR_HEIGHT) || 2;
            return b `
            <svg class="admin-pulse-bar" width="24" height=${MAX_BAR_HEIGHT} viewBox="0 0 24 ${MAX_BAR_HEIGHT}" preserveAspectRatio="none" aria-hidden="true">
                <rect x="0" y=${MAX_BAR_HEIGHT - height} width="24" height=${height} rx="3"></rect>
            </svg>
        `;
        }
    };
    _PaySignalPulsePage__load_accessor_storage = new WeakMap();
    _PaySignalPulsePage__report_accessor_storage = new WeakMap();
    __decorate([
        r()
    ], PaySignalPulsePage.prototype, "_load", null);
    __decorate([
        r()
    ], PaySignalPulsePage.prototype, "_report", null);
    PaySignalPulsePage = __decorate([
        t$2('paysignal-pulse-page')
    ], PaySignalPulsePage);

    // What the Setup API sends, and the words the page shows for it.
    const STATUSES = {
        ok: { label: 'OK', tone: 'ok' },
        info: { label: 'Info', tone: 'muted' },
        warning: { label: 'Warning', tone: 'plain' },
        problem: { label: 'Problem', tone: 'danger' },
    };
    function statusLabel(status) {
        return STATUSES[status]?.label ?? status;
    }
    function statusTone(status) {
        return STATUSES[status]?.tone ?? 'muted';
    }
    /** Every finding in a report, its settings' and its destinations'. */
    function findingsOf(report) {
        return [...report.settings, ...report.destinations.flatMap(d => d.findings)];
    }
    /** One line for the whole report: "2 problems", "1 warning", or "All clear". Problems outrank warnings. */
    function reportSummary(report) {
        const findings = findingsOf(report);
        const problems = findings.filter(f => f.status === 'problem').length;
        if (problems > 0)
            return { text: `${problems} ${problems === 1 ? 'problem' : 'problems'}`, status: 'problem' };
        const warnings = findings.filter(f => f.status === 'warning').length;
        if (warnings > 0)
            return { text: `${warnings} ${warnings === 1 ? 'warning' : 'warnings'}`, status: 'warning' };
        return { text: 'All clear', status: 'ok' };
    }
    /** "paddle" as a person reads it. */
    function providerName(provider) {
        return provider ? provider[0].toUpperCase() + provider.slice(1) : provider;
    }

    // What the Reconciliation API sends, and the words the page shows for it.
    const FLAG_KINDS = {
        'event-never-sent': 'Never sent',
        'delivered-not-logged': 'Delivered, not logged',
        'rejected': 'Rejected',
        'handler-failed': 'Handler failed',
    };
    function flagLabel(kind) {
        return FLAG_KINDS[kind] ?? kind;
    }
    /** One line for the whole report: "2 mismatches", "No mismatches", or "Incomplete". Findings with a problem
     *  outrank a clean flag list. A warning means part of the window was not compared (a list was cut short),
     *  so no flags is not all clear. */
    function reconciliationSummary(report) {
        const problem = report.findings.find(f => f.status === 'problem');
        if (problem)
            return { text: 'Could not run', status: 'problem' };
        const incomplete = report.findings.some(f => f.status === 'warning');
        const count = report.flags.length;
        if (count > 0) {
            const mismatches = `${count} ${count === 1 ? 'mismatch' : 'mismatches'}`;
            return { text: incomplete ? `${mismatches}, incomplete` : mismatches, status: 'problem' };
        }
        return incomplete ? { text: 'Incomplete', status: 'warning' } : { text: 'No mismatches', status: 'ok' };
    }

    var _PaySignalReconciliationPage__load_accessor_storage, _PaySignalReconciliationPage__reports_accessor_storage, _PaySignalReconciliationPage__checking_accessor_storage;
    /**
     * Paddle's own events against what it says it sent this app's destination, against what actually arrived
     * in the log — live, over the last week.
     */
    let PaySignalReconciliationPage = class PaySignalReconciliationPage extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalReconciliationPage__load_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalReconciliationPage__reports_accessor_storage.set(this, []);
            _PaySignalReconciliationPage__checking_accessor_storage.set(this, false);
        }
        get _load() { return __classPrivateFieldGet(this, _PaySignalReconciliationPage__load_accessor_storage, "f"); }
        set _load(value) { __classPrivateFieldSet(this, _PaySignalReconciliationPage__load_accessor_storage, value, "f"); }
        get _reports() { return __classPrivateFieldGet(this, _PaySignalReconciliationPage__reports_accessor_storage, "f"); }
        set _reports(value) { __classPrivateFieldSet(this, _PaySignalReconciliationPage__reports_accessor_storage, value, "f"); }
        get _checking() { return __classPrivateFieldGet(this, _PaySignalReconciliationPage__checking_accessor_storage, "f"); }
        set _checking(value) { __classPrivateFieldSet(this, _PaySignalReconciliationPage__checking_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            void this._check();
        }
        async _check() {
            this._checking = true;
            const result = await adminApi.getJson('reconciliation');
            this._checking = false;
            if (!result.ok) {
                this._load = result.status === 404 ? { kind: 'log-off' } : { kind: 'error', status: result.status };
                return;
            }
            this._reports = result.data.providers;
            this._load = { kind: 'loaded' };
        }
        render() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="rl-column rl-gap-s">
                    <div class="rl-row rl-justify-between rl-align-center">
                        <h1>Reconciliation</h1>
                        <button type="button" class="admin-btn" ?disabled=${this._checking} @click=${this._check}>
                            ${this._checking ? 'Checking…' : 'Check again'}
                        </button>
                    </div>
                    <p class="admin-lede">
                        The provider's own events against what it says it sent this app's destination, against what
                        actually arrived in the log — live, over the last week. Read only; nothing is changed or stored.
                    </p>
                </div>
                ${this._body()}
            </div>
        `;
        }
        _body() {
            const load = this._load;
            switch (load.kind) {
                case 'loading':
                    return b `<p>Checking…</p>`;
                case 'log-off':
                    return b `
                    <div class="admin-notice rl-column rl-gap-s">
                        <strong>The delivery log is off.</strong>
                        <span>Reconciliation compares Paddle's account against the log, so it needs one — see Deliveries.</span>
                    </div>
                `;
                case 'error':
                    return b `<p role="alert">Could not run the check${load.status ? ` (${load.status})` : ''}. Try again shortly.</p>`;
                case 'loaded':
                    return this._reports.length === 0
                        ? b `<p class="admin-muted">No payment provider registered here can reconcile itself.</p>`
                        : b `${this._reports.map(report => this._report(report))}`;
            }
        }
        _report(report) {
            const summary = reconciliationSummary(report);
            return b `
            <section class="rl-column rl-gap-m" aria-label=${providerName(report.provider)}>
                <div class="rl-row rl-gap-m rl-align-center">
                    <h2>${providerName(report.provider)}</h2>
                    <span class="admin-badge admin-badge--${statusTone(summary.status)}">${summary.text}</span>
                    <span class="admin-muted">${formatTime(report.windowStart)} – ${formatTime(report.windowEnd)}</span>
                </div>
                <div class="admin-card rl-column rl-gap-m">
                    ${this._findings(report.findings)}
                </div>
                ${report.flags.length > 0 ? this._flags(report.flags) : A}
            </section>
        `;
        }
        _findings(findings) {
            return b `
            <ul class="admin-findings rl-column rl-gap-m">
                ${findings.map(finding => b `
                    <li class="rl-row rl-gap-m rl-align-start">
                        <span class="admin-finding__status">
                            <span class="admin-badge admin-badge--${statusTone(finding.status)}">${statusLabel(finding.status)}</span>
                        </span>
                        <div class="rl-column rl-gap-xs rl-width-fill">
                            <strong>${finding.title}</strong>
                            <span>${finding.detail}</span>
                        </div>
                    </li>
                `)}
            </ul>
        `;
        }
        _flags(flags) {
            return b `
            <div class="admin-table-wrap">
                <table class="admin-table">
                    <thead>
                        <tr>
                            <th>Kind</th>
                            <th>When</th>
                            <th>Event</th>
                            <th>Detail</th>
                        </tr>
                    </thead>
                    <tbody>
                        ${flags.map(flag => b `
                            <tr>
                                <td><span class="admin-badge admin-badge--danger">${flagLabel(flag.kind)}</span></td>
                                <td class="rl-text-nowrap" title=${flag.at}>${formatTime(flag.at)}</td>
                                <td>
                                    ${flag.eventType ?? b `<span class="admin-muted">—</span>`}
                                    ${flag.eventId ? b `<div class="admin-mono admin-muted">${flag.eventId}</div>` : A}
                                </td>
                                <td>${flag.detail}</td>
                            </tr>
                        `)}
                    </tbody>
                </table>
            </div>
        `;
        }
    };
    _PaySignalReconciliationPage__load_accessor_storage = new WeakMap();
    _PaySignalReconciliationPage__reports_accessor_storage = new WeakMap();
    _PaySignalReconciliationPage__checking_accessor_storage = new WeakMap();
    __decorate([
        r()
    ], PaySignalReconciliationPage.prototype, "_load", null);
    __decorate([
        r()
    ], PaySignalReconciliationPage.prototype, "_reports", null);
    __decorate([
        r()
    ], PaySignalReconciliationPage.prototype, "_checking", null);
    PaySignalReconciliationPage = __decorate([
        t$2('paysignal-reconciliation-page')
    ], PaySignalReconciliationPage);

    var _PaySignalSetupPage__load_accessor_storage, _PaySignalSetupPage__reports_accessor_storage, _PaySignalSetupPage__checking_accessor_storage;
    /** Each provider's settings checked live against its account there: read-only, stored nowhere. */
    let PaySignalSetupPage = class PaySignalSetupPage extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalSetupPage__load_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalSetupPage__reports_accessor_storage.set(this, []);
            _PaySignalSetupPage__checking_accessor_storage.set(this, false);
        }
        get _load() { return __classPrivateFieldGet(this, _PaySignalSetupPage__load_accessor_storage, "f"); }
        set _load(value) { __classPrivateFieldSet(this, _PaySignalSetupPage__load_accessor_storage, value, "f"); }
        get _reports() { return __classPrivateFieldGet(this, _PaySignalSetupPage__reports_accessor_storage, "f"); }
        set _reports(value) { __classPrivateFieldSet(this, _PaySignalSetupPage__reports_accessor_storage, value, "f"); }
        get _checking() { return __classPrivateFieldGet(this, _PaySignalSetupPage__checking_accessor_storage, "f"); }
        set _checking(value) { __classPrivateFieldSet(this, _PaySignalSetupPage__checking_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            void this._check();
        }
        /** Asks the provider afresh. The last answer stays on screen while the next one comes. */
        async _check() {
            this._checking = true;
            const result = await adminApi.getJson('setup');
            this._checking = false;
            if (!result.ok) {
                this._load = { kind: 'error', status: result.status };
                return;
            }
            this._reports = result.data.providers;
            this._load = { kind: 'loaded' };
        }
        render() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="rl-column rl-gap-s">
                    <div class="rl-row rl-justify-between rl-align-center">
                        <h1>Setup</h1>
                        <button type="button" class="admin-btn" ?disabled=${this._checking} @click=${this._check}>
                            ${this._checking ? 'Checking…' : 'Check again'}
                        </button>
                    </div>
                    <p class="admin-lede">
                        This app's payment settings checked against its account at the provider, live: the webhook
                        destinations there, the events they send, and the secret they sign with. Read only; nothing is
                        changed or stored.
                    </p>
                </div>
                ${this._body()}
            </div>
        `;
        }
        _body() {
            const load = this._load;
            switch (load.kind) {
                case 'loading':
                    return b `<p>Checking…</p>`;
                case 'error':
                    return b `<p role="alert">Could not run the check${load.status ? ` (${load.status})` : ''}. Try again shortly.</p>`;
                case 'loaded':
                    return this._reports.length === 0
                        ? b `<p class="admin-muted">No payment provider registered here can check its own setup.</p>`
                        : b `${this._reports.map(report => this._report(report))}`;
            }
        }
        _report(report) {
            const summary = reportSummary(report);
            return b `
            <section class="rl-column rl-gap-m" aria-label=${providerName(report.provider)}>
                <div class="rl-row rl-gap-m rl-align-center">
                    <h2>${providerName(report.provider)}</h2>
                    <span class="admin-badge admin-badge--${statusTone(summary.status)}">${summary.text}</span>
                </div>
                <div class="admin-card rl-column rl-gap-m">
                    <h3>This app</h3>
                    ${this._findings(report.settings)}
                </div>
                ${report.destinations.map(destination => this._destination(destination))}
            </section>
        `;
        }
        _destination(destination) {
            return b `
            <div class="admin-card rl-column rl-gap-m">
                <div class="rl-column rl-gap-xs">
                    <div class="rl-row rl-gap-s rl-align-center">
                        <h3>${destination.name}</h3>
                        ${n(destination.usesThisSecret, () => b `<span class="admin-badge admin-badge--ok">This app's destination</span>`)}
                        ${n(destination.atThisHost, () => b `<span class="admin-badge admin-badge--muted">This address</span>`)}
                    </div>
                    <span class="admin-mono admin-muted">${destination.url}</span>
                </div>
                ${this._findings(destination.findings)}
            </div>
        `;
        }
        _findings(findings) {
            return b `
            <ul class="admin-findings rl-column rl-gap-m">
                ${findings.map(finding => b `
                    <li class="rl-row rl-gap-m rl-align-start">
                        <span class="admin-finding__status">
                            <span class="admin-badge admin-badge--${statusTone(finding.status)}">${statusLabel(finding.status)}</span>
                        </span>
                        <div class="rl-column rl-gap-xs rl-width-fill">
                            <strong>${finding.title}</strong>
                            <span>${finding.detail}</span>
                            ${finding.items.length > 0
            ? b `
                                    <ul class="admin-detail__list rl-column rl-gap-xs">
                                        ${finding.items.map(item => b `<li class="admin-mono">${item}</li>`)}
                                    </ul>
                                `
            : A}
                        </div>
                    </li>
                `)}
            </ul>
        `;
        }
    };
    _PaySignalSetupPage__load_accessor_storage = new WeakMap();
    _PaySignalSetupPage__reports_accessor_storage = new WeakMap();
    _PaySignalSetupPage__checking_accessor_storage = new WeakMap();
    __decorate([
        r()
    ], PaySignalSetupPage.prototype, "_load", null);
    __decorate([
        r()
    ], PaySignalSetupPage.prototype, "_reports", null);
    __decorate([
        r()
    ], PaySignalSetupPage.prototype, "_checking", null);
    PaySignalSetupPage = __decorate([
        t$2('paysignal-setup-page')
    ], PaySignalSetupPage);

    var _PaySignalTestEventsPage__load_accessor_storage, _PaySignalTestEventsPage__providers_accessor_storage, _PaySignalTestEventsPage__send_accessor_storage, _PaySignalTestEventsPage__provider_accessor_storage, _PaySignalTestEventsPage__eventType_accessor_storage;
    /** Fires one of the provider's own events at this app's destination, live, and shows how the delivery went. */
    let PaySignalTestEventsPage = class PaySignalTestEventsPage extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalTestEventsPage__load_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalTestEventsPage__providers_accessor_storage.set(this, []);
            _PaySignalTestEventsPage__send_accessor_storage.set(this, { kind: 'idle' });
            _PaySignalTestEventsPage__provider_accessor_storage.set(this, '');
            _PaySignalTestEventsPage__eventType_accessor_storage.set(this, '');
        }
        get _load() { return __classPrivateFieldGet(this, _PaySignalTestEventsPage__load_accessor_storage, "f"); }
        set _load(value) { __classPrivateFieldSet(this, _PaySignalTestEventsPage__load_accessor_storage, value, "f"); }
        get _providers() { return __classPrivateFieldGet(this, _PaySignalTestEventsPage__providers_accessor_storage, "f"); }
        set _providers(value) { __classPrivateFieldSet(this, _PaySignalTestEventsPage__providers_accessor_storage, value, "f"); }
        get _send() { return __classPrivateFieldGet(this, _PaySignalTestEventsPage__send_accessor_storage, "f"); }
        set _send(value) { __classPrivateFieldSet(this, _PaySignalTestEventsPage__send_accessor_storage, value, "f"); }
        get _provider() { return __classPrivateFieldGet(this, _PaySignalTestEventsPage__provider_accessor_storage, "f"); }
        set _provider(value) { __classPrivateFieldSet(this, _PaySignalTestEventsPage__provider_accessor_storage, value, "f"); }
        get _eventType() { return __classPrivateFieldGet(this, _PaySignalTestEventsPage__eventType_accessor_storage, "f"); }
        set _eventType(value) { __classPrivateFieldSet(this, _PaySignalTestEventsPage__eventType_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            void this._fetch();
        }
        async _fetch() {
            const result = await adminApi.getJson('test-events');
            if (!result.ok) {
                this._load = { kind: 'error', status: result.status };
                return;
            }
            this._providers = result.data.providers;
            this._provider = this._providers[0]?.provider ?? '';
            this._eventType = this._providers[0]?.eventTypes[0] ?? '';
            this._load = { kind: 'loaded' };
        }
        async _onSubmit(e) {
            e.preventDefault();
            if (!this._provider || !this._eventType)
                return;
            this._send = { kind: 'sending' };
            const provider = this._provider;
            const result = await adminApi.postJson('test-events', { provider, eventType: this._eventType });
            this._send = result.ok ? { kind: 'sent', result: result.data, provider } : { kind: 'error', status: result.status };
        }
        _onProviderChange(e) {
            this._provider = e.target.value;
            this._eventType = this._providers.find(p => p.provider === this._provider)?.eventTypes[0] ?? '';
        }
        _onEventTypeChange(e) {
            this._eventType = e.target.value;
        }
        /** The event's deliveries, under the provider it was sent through. */
        _openInDeliveries(eventId, provider) {
            adminNavigate(`/deliveries?${filterQuery({ kind: 'event', value: eventId, provider })}`);
        }
        render() {
            return b `
            <div class="rl-column rl-gap-l">
                <div class="rl-column rl-gap-s">
                    <h1>Send test event</h1>
                    <p class="admin-lede">
                        Fires a real, simulated event at this app's destination and shows how the delivery went — the
                        manual end-to-end check, automated. Its payload is the provider's own demo data, so it
                        usually arrives as an ordinary delivery rather than raising a signal: this proves the pipe
                        works, not the business logic behind it.
                    </p>
                </div>
                ${this._body()}
            </div>
        `;
        }
        _body() {
            const load = this._load;
            switch (load.kind) {
                case 'loading':
                    return b `<p>Loading…</p>`;
                case 'error':
                    return b `<p role="alert">Could not load this page${load.status ? ` (${load.status})` : ''}. Try again shortly.</p>`;
                case 'loaded':
                    return this._providers.length === 0
                        ? b `<p class="admin-muted">No payment provider registered here can send a test event.</p>`
                        : b `${this._form()}${this._result()}`;
            }
        }
        _form() {
            const provider = this._providers.find(p => p.provider === this._provider);
            const sending = this._send.kind === 'sending';
            return b `
            <form class="admin-filter rl-row rl-gap-s" @submit=${(e) => void this._onSubmit(e)}>
                ${n(this._providers.length > 1, () => b `
                    <select aria-label="Provider" .value=${this._provider} @change=${this._onProviderChange}>
                        ${this._providers.map(p => b `<option value=${p.provider}>${providerName(p.provider)}</option>`)}
                    </select>
                `)}
                <select aria-label="Event" .value=${this._eventType} @change=${this._onEventTypeChange}>
                    ${(provider?.eventTypes ?? []).map(type => b `<option value=${type}>${type}</option>`)}
                </select>
                <button type="submit" class="admin-btn" ?disabled=${sending}>${sending ? 'Sending…' : 'Send'}</button>
            </form>
        `;
        }
        _result() {
            const send = this._send;
            switch (send.kind) {
                case 'idle':
                case 'sending':
                    return b ``;
                case 'error':
                    return b `<p role="alert">Could not send it${send.status ? ` (${send.status})` : ''}. Try again shortly.</p>`;
                case 'sent':
                    return b `
                    <div class="admin-notice rl-column rl-gap-s">
                        <strong>${send.result.ok ? 'Sent.' : 'Not sent.'}</strong>
                        <span>${send.result.detail}</span>
                        ${n(send.result.eventId, eventId => b `
                            <button type="button" class="admin-btn" @click=${() => this._openInDeliveries(eventId, send.provider)}>
                                Open in Deliveries
                            </button>
                        `)}
                    </div>
                `;
            }
        }
    };
    _PaySignalTestEventsPage__load_accessor_storage = new WeakMap();
    _PaySignalTestEventsPage__providers_accessor_storage = new WeakMap();
    _PaySignalTestEventsPage__send_accessor_storage = new WeakMap();
    _PaySignalTestEventsPage__provider_accessor_storage = new WeakMap();
    _PaySignalTestEventsPage__eventType_accessor_storage = new WeakMap();
    __decorate([
        r()
    ], PaySignalTestEventsPage.prototype, "_load", null);
    __decorate([
        r()
    ], PaySignalTestEventsPage.prototype, "_providers", null);
    __decorate([
        r()
    ], PaySignalTestEventsPage.prototype, "_send", null);
    __decorate([
        r()
    ], PaySignalTestEventsPage.prototype, "_provider", null);
    __decorate([
        r()
    ], PaySignalTestEventsPage.prototype, "_eventType", null);
    PaySignalTestEventsPage = __decorate([
        t$2('paysignal-test-events-page')
    ], PaySignalTestEventsPage);

    // An explicit data-theme attribute overrides the system setting (see admin.css). Stored under this
    // area's own key: the page is one origin with whatever app hosts PaySignal, and another library's
    // admin area there keeps its own choice under its own key.
    const STORAGE_KEY = 'paysignal-admin-theme';
    function initTheme() {
        try {
            const saved = localStorage.getItem(STORAGE_KEY);
            if (saved === 'dark' || saved === 'light')
                document.documentElement.setAttribute('data-theme', saved);
        }
        catch { /* storage unavailable (private mode, blocked): the system setting applies */ }
    }
    function toggleTheme() {
        const next = isDark() ? 'light' : 'dark';
        document.documentElement.setAttribute('data-theme', next);
        try {
            localStorage.setItem(STORAGE_KEY, next);
        }
        catch { /* the toggle still holds for this visit */ }
    }
    function isDark() {
        const explicit = document.documentElement.getAttribute('data-theme');
        if (explicit === 'dark')
            return true;
        if (explicit === 'light')
            return false;
        return window.matchMedia('(prefers-color-scheme: dark)').matches;
    }

    var _PaySignalAdminApp_version_accessor_storage, _PaySignalAdminApp__view_accessor_storage, _PaySignalAdminApp__self_accessor_storage, _PaySignalAdminApp__route_accessor_storage;
    // Circle-half: a generic light/dark glyph, drawn in currentColor.
    const THEME_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" fill="currentColor" viewBox="0 0 256 256" aria-hidden="true" focusable="false"><path d="M128,24A104,104,0,1,0,232,128,104.11,104.11,0,0,0,128,24Zm8,16.37a86.4,86.4,0,0,1,16,3V212.67a86.4,86.4,0,0,1-16,3Zm32,9.26a87.81,87.81,0,0,1,16,10.54V195.83a87.81,87.81,0,0,1-16,10.54ZM40,128a88.11,88.11,0,0,1,80-87.63V215.63A88.11,88.11,0,0,1,40,128Zm160,50.54V77.46a87.82,87.82,0,0,1,0,101.08Z"></path></svg>`;
    // Bars: counts over time.
    const PULSE_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
    <rect x="4" y="12" width="4" height="8" rx="1"/>
    <rect x="10" y="5" width="4" height="15" rx="1"/>
    <rect x="16" y="9" width="4" height="11" rx="1"/>
</svg>`;
    // A tray with an arrow into it: deliveries arriving.
    const DELIVERIES_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
    <path d="M3 13h5l1.5 3h5l1.5-3h5v5a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/>
    <path d="M12 3v7"/>
    <path d="m8.5 6.5 3.5 3.5 3.5-3.5"/>
</svg>`;
    // Two overlapping circles: matching one account of events against another.
    const RECONCILIATION_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
    <circle cx="9.5" cy="12" r="6.5"/>
    <circle cx="14.5" cy="12" r="6.5"/>
</svg>`;
    // A check in a circle: the setup, checked.
    const SETUP_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
    <circle cx="12" cy="12" r="8.5"/>
    <path d="m8.5 12.2 2.4 2.4 4.6-4.8"/>
</svg>`;
    // A paper plane: one event, sent.
    const TEST_EVENT_ICON = b `<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
    <line x1="21" y1="3" x2="11" y2="13"/>
    <polygon points="21 3 14.5 21 11 13 3 9.5 21 3"/>
</svg>`;
    exports.PaySignalAdminApp = class PaySignalAdminApp extends i$2 {
        constructor() {
            super(...arguments);
            _PaySignalAdminApp_version_accessor_storage.set(this, '');
            _PaySignalAdminApp__view_accessor_storage.set(this, { kind: 'loading' });
            _PaySignalAdminApp__self_accessor_storage.set(this, null);
            _PaySignalAdminApp__route_accessor_storage.set(this, { page: 'pulse' });
            this._onPopState = () => { this._route = parseRoute(); };
        }
        /** The package version, filled in by the server; shown at the foot of the sidebar. */
        get version() { return __classPrivateFieldGet(this, _PaySignalAdminApp_version_accessor_storage, "f"); }
        set version(value) { __classPrivateFieldSet(this, _PaySignalAdminApp_version_accessor_storage, value, "f"); }
        get _view() { return __classPrivateFieldGet(this, _PaySignalAdminApp__view_accessor_storage, "f"); }
        set _view(value) { __classPrivateFieldSet(this, _PaySignalAdminApp__view_accessor_storage, value, "f"); }
        get _self() { return __classPrivateFieldGet(this, _PaySignalAdminApp__self_accessor_storage, "f"); }
        set _self(value) { __classPrivateFieldSet(this, _PaySignalAdminApp__self_accessor_storage, value, "f"); }
        get _route() { return __classPrivateFieldGet(this, _PaySignalAdminApp__route_accessor_storage, "f"); }
        set _route(value) { __classPrivateFieldSet(this, _PaySignalAdminApp__route_accessor_storage, value, "f"); }
        createRenderRoot() {
            return this;
        }
        connectedCallback() {
            super.connectedCallback();
            initTheme();
            // Read once, straight from the markup the server wrote: they never change after load.
            adminApi.init(this.getAttribute('token-url') ?? '', this.getAttribute('token-field') ?? '', this.getAttribute('app-root') ?? '');
            this._route = parseRoute();
            window.addEventListener('popstate', this._onPopState);
            void this._boot();
        }
        disconnectedCallback() {
            super.disconnectedCallback();
            window.removeEventListener('popstate', this._onPopState);
        }
        async _boot() {
            if (!await adminApi.refresh()) {
                this._view = { kind: 'sign-in-required' };
                return;
            }
            const result = await adminApi.getJson('self');
            if (result.ok) {
                this._self = result.data;
                this._view = { kind: 'allowed' };
                return;
            }
            this._view = result.status === 401 ? { kind: 'sign-in-required' }
                : result.status === 403 ? { kind: 'forbidden' }
                    : { kind: 'error', status: result.status };
        }
        render() {
            return b `
            ${this._header()}
            ${this._body()}
        `;
        }
        _body() {
            const view = this._view;
            switch (view.kind) {
                case 'loading':
                    return b `<main class="admin-main"><p>Loading…</p></main>`;
                case 'sign-in-required':
                    return b `
                    <main class="admin-main">
                        <p>Sign in to the app first, then reopen this page.</p>
                        <a href=${adminApi.appRoot}>Go to the app</a>
                    </main>
                `;
                case 'forbidden':
                    return b `
                    <main class="admin-main">
                        <p>You're signed in, but this account doesn't have access to the admin area.</p>
                    </main>
                `;
                case 'error':
                    return b `
                    <main class="admin-main">
                        <p>The admin area could not be reached${view.status ? ` (${view.status})` : ''}. Try reloading the page.</p>
                    </main>
                `;
                case 'allowed':
                    return b `
                    <div class="admin-shell rl-row rl-nowrap rl-align-stretch">
                        ${this._sidebar()}
                        <main class="admin-main rl-width-fill rl-scroll">
                            ${this._page()}
                        </main>
                    </div>
                `;
            }
        }
        _header() {
            return b `
            <header class="admin-topbar rl-row rl-justify-between rl-align-center">
                <div class="rl-row rl-gap-m rl-align-center">
                    ${PAYSIGNAL_MARK}
                    <span class="admin-topbar__name">PaySignal</span>
                    <span class="admin-topbar__label">ADMIN</span>
                </div>
                <div class="rl-row rl-gap-m rl-align-center">
                    ${this._self ? b `<span class="admin-topbar__user">${this._self.name || this._self.email}</span>` : A}
                    <button class="admin-theme-btn" @click=${toggleTheme} aria-label="Toggle theme">
                        ${THEME_ICON}
                    </button>
                </div>
            </header>
        `;
        }
        _sidebar() {
            const page = this._route.page;
            // The version sits beside the nav, not in it: it is not one of the links.
            return b `
            <div class="admin-sidebar rl-column rl-gap-xs">
                <nav aria-label="Admin sections" class="rl-column rl-gap-xs">
                    ${this._link('/', 'Pulse', PULSE_ICON, page === 'pulse')}
                    ${this._link('/deliveries', 'Deliveries', DELIVERIES_ICON, page === 'deliveries')}
                    ${this._link('/reconciliation', 'Reconciliation', RECONCILIATION_ICON, page === 'reconciliation')}
                    ${this._link('/setup', 'Setup', SETUP_ICON, page === 'setup')}
                    ${this._link('/test-events', 'Send test event', TEST_EVENT_ICON, page === 'test-events')}
                </nav>
                <span class="admin-sidebar-version" title="PaySignal version">(${this.version})</span>
            </div>
        `;
        }
        _link(path, label, icon, active) {
            return b `
            <a href="${adminApi.root}${path}"
               class=${e({ 'admin-nav-link': true, 'admin-nav-link--active': active })}
               aria-current=${active ? 'page' : A}
               @click=${(e) => this._onNavClick(e, path)}>
                <span class="admin-nav-link__icon">${icon}</span>
                <span>${label}</span>
            </a>
        `;
        }
        /** Moves within the page on a plain click, and leaves a modified one (new tab, new window) to the
         *  browser: the links are real addresses, so both work. */
        _onNavClick(e, path) {
            if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey)
                return;
            e.preventDefault();
            adminNavigate(path);
        }
        _page() {
            switch (this._route.page) {
                case 'deliveries':
                    return b `<paysignal-deliveries-page></paysignal-deliveries-page>`;
                case 'reconciliation':
                    return b `<paysignal-reconciliation-page></paysignal-reconciliation-page>`;
                case 'setup':
                    return b `<paysignal-setup-page></paysignal-setup-page>`;
                case 'test-events':
                    return b `<paysignal-test-events-page></paysignal-test-events-page>`;
                case 'pulse':
                    return b `<paysignal-pulse-page></paysignal-pulse-page>`;
            }
        }
    };
    _PaySignalAdminApp_version_accessor_storage = new WeakMap();
    _PaySignalAdminApp__view_accessor_storage = new WeakMap();
    _PaySignalAdminApp__self_accessor_storage = new WeakMap();
    _PaySignalAdminApp__route_accessor_storage = new WeakMap();
    __decorate([
        n$1()
    ], exports.PaySignalAdminApp.prototype, "version", null);
    __decorate([
        r()
    ], exports.PaySignalAdminApp.prototype, "_view", null);
    __decorate([
        r()
    ], exports.PaySignalAdminApp.prototype, "_self", null);
    __decorate([
        r()
    ], exports.PaySignalAdminApp.prototype, "_route", null);
    exports.PaySignalAdminApp = __decorate([
        t$2('paysignal-admin-app')
    ], exports.PaySignalAdminApp);

    return exports;

})({});
//# sourceMappingURL=admin.js.map
