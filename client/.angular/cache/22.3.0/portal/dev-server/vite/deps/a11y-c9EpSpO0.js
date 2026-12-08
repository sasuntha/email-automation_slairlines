import { $n as Output, En as ElementRef, In as Input, Mc as InjectionToken, Mr as afterNextRender, Nc as Injector, O as booleanAttribute, Pl as ɵɵdefineInjector, Tc as EventEmitter, Vc as NgZone, Wi as setClassMetadata, ar as RendererFactory2, ca as ɵɵNgOnChangesFeature, dr as Service, hc as APP_ID, io as ɵɵdefineNgModule, ml as inject, oo as ɵɵdefineService, qn as NgModule, ro as ɵɵdefineDirective, wn as Directive, yc as DOCUMENT } from "./core-DCbbDZWM.js";
import { Qn as Subject, T as skip, Tt as debounceTime, Xt as filter, Zn as BehaviorSubject, g as takeUntil, gt as distinctUntilChanged, jn as of, rr as Observable, vn as map } from "./esm5-Doa4YBQt.js";
import { t as Platform } from "./_platform-chunk-CUlDV5-Q.js";
import { n as coerceElement, r as coerceNumberProperty } from "./_element-chunk-BvnP0gZt.js";
import { n as _defineProperty, t as _objectSpread2 } from "./objectSpread2-7HcptuV8.js";
import { t as _CdkPrivateStyleLoader } from "./_style-loader-chunk-BMwFvpTF.js";
import { n as _setInnerHtml, t as _VisuallyHiddenLoader } from "./private-BwWnEaSy.js";
import { i as BreakpointObserver } from "./_animation-chunk-C3lvXwSN.js";
import { DomSanitizer } from "./@angular_platform-browser.js";
// node_modules/@angular/cdk/fesm2022/_fake-event-detection-chunk.mjs
function isFakeMousedownFromScreenReader(event) {
	return event.buttons === 0 || event.detail === 0;
}
function isFakeTouchstartFromScreenReader(event) {
	const touch = event.touches && event.touches[0] || event.changedTouches && event.changedTouches[0];
	return !!touch && touch.identifier === -1 && (touch.radiusX == null || touch.radiusX === 1) && (touch.radiusY == null || touch.radiusY === 1);
}
// node_modules/@angular/cdk/fesm2022/_shadow-dom-chunk.mjs
var shadowDomIsSupported;
function _supportsShadowDom() {
	if (shadowDomIsSupported == null) {
		const head = typeof document !== "undefined" ? document.head : null;
		shadowDomIsSupported = !!(head && (head.createShadowRoot || head.attachShadow));
	}
	return shadowDomIsSupported;
}
function _getShadowRoot(element) {
	if (_supportsShadowDom()) {
		const rootNode = element.getRootNode ? element.getRootNode() : null;
		if (typeof ShadowRoot !== "undefined" && ShadowRoot && rootNode instanceof ShadowRoot) return rootNode;
	}
	return null;
}
function _getFocusedElementPierceShadowDom() {
	let activeElement = typeof document !== "undefined" && document ? document.activeElement : null;
	while (activeElement && activeElement.shadowRoot) {
		const newActiveElement = activeElement.shadowRoot.activeElement;
		if (newActiveElement === activeElement) break;
		else activeElement = newActiveElement;
	}
	return activeElement;
}
function _getEventTarget(event) {
	if (event.composedPath) try {
		return event.composedPath()[0];
	} catch (_unused) {}
	return event.target;
}
// node_modules/@angular/cdk/fesm2022/_passive-listeners-chunk.mjs
var supportsPassiveEvents;
function supportsPassiveEventListeners() {
	if (supportsPassiveEvents == null && typeof window !== "undefined") try {
		window.addEventListener("test", null, Object.defineProperty({}, "passive", { get: () => supportsPassiveEvents = true }));
	} finally {
		supportsPassiveEvents = supportsPassiveEvents || false;
	}
	return supportsPassiveEvents;
}
function normalizePassiveListenerOptions(options) {
	return supportsPassiveEventListeners() ? options : !!options.capture;
}
// node_modules/@angular/cdk/fesm2022/_focus-monitor-chunk.mjs
var _InputModalityDetector;
var _FocusMonitor;
var _CdkMonitorFocus;
var INPUT_MODALITY_DETECTOR_OPTIONS = new InjectionToken("cdk-input-modality-detector-options");
var INPUT_MODALITY_DETECTOR_DEFAULT_OPTIONS = { ignoreKeys: [
	18,
	17,
	224,
	91,
	16
] };
var TOUCH_BUFFER_MS = 650;
var modalityEventListenerOptions = {
	passive: true,
	capture: true
};
var InputModalityDetector = class {
	get mostRecentModality() {
		return this._modality.value;
	}
	constructor() {
		_defineProperty(this, "_platform", inject(Platform));
		_defineProperty(this, "_listenerCleanups", void 0);
		_defineProperty(this, "modalityDetected", void 0);
		_defineProperty(this, "modalityChanged", void 0);
		_defineProperty(this, "_mostRecentTarget", null);
		_defineProperty(this, "_modality", new BehaviorSubject(null));
		_defineProperty(this, "_options", void 0);
		_defineProperty(this, "_lastTouchMs", 0);
		_defineProperty(this, "_onKeydown", (event) => {
			var _this$_options;
			if ((_this$_options = this._options) === null || _this$_options === void 0 || (_this$_options = _this$_options.ignoreKeys) === null || _this$_options === void 0 ? void 0 : _this$_options.some((keyCode) => keyCode === event.keyCode)) return;
			this._modality.next("keyboard");
			this._mostRecentTarget = _getEventTarget(event);
		});
		_defineProperty(this, "_onMousedown", (event) => {
			if (Date.now() - this._lastTouchMs < TOUCH_BUFFER_MS) return;
			this._modality.next(isFakeMousedownFromScreenReader(event) ? "keyboard" : "mouse");
			this._mostRecentTarget = _getEventTarget(event);
		});
		_defineProperty(this, "_onTouchstart", (event) => {
			if (isFakeTouchstartFromScreenReader(event)) {
				this._modality.next("keyboard");
				return;
			}
			this._lastTouchMs = Date.now();
			this._modality.next("touch");
			this._mostRecentTarget = _getEventTarget(event);
		});
		const ngZone = inject(NgZone);
		const document = inject(DOCUMENT);
		const options = inject(INPUT_MODALITY_DETECTOR_OPTIONS, { optional: true });
		this._options = _objectSpread2(_objectSpread2({}, INPUT_MODALITY_DETECTOR_DEFAULT_OPTIONS), options);
		this.modalityDetected = this._modality.pipe(skip(1));
		this.modalityChanged = this.modalityDetected.pipe(distinctUntilChanged());
		if (this._platform.isBrowser) {
			const renderer = inject(RendererFactory2).createRenderer(null, null);
			this._listenerCleanups = ngZone.runOutsideAngular(() => {
				return [
					renderer.listen(document, "keydown", this._onKeydown, modalityEventListenerOptions),
					renderer.listen(document, "mousedown", this._onMousedown, modalityEventListenerOptions),
					renderer.listen(document, "touchstart", this._onTouchstart, modalityEventListenerOptions)
				];
			});
		}
	}
	ngOnDestroy() {
		var _this$_listenerCleanu;
		this._modality.complete();
		(_this$_listenerCleanu = this._listenerCleanups) === null || _this$_listenerCleanu === void 0 || _this$_listenerCleanu.forEach((cleanup) => cleanup());
	}
};
_InputModalityDetector = InputModalityDetector;
_defineProperty(InputModalityDetector, "ɵfac", function InputModalityDetector_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _InputModalityDetector)();
});
_defineProperty(InputModalityDetector, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _InputModalityDetector,
	factory: _InputModalityDetector.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(InputModalityDetector, [{ type: Service }], () => [], null);
})();
var FocusMonitorDetectionMode;
(function(FocusMonitorDetectionMode) {
	FocusMonitorDetectionMode[FocusMonitorDetectionMode["IMMEDIATE"] = 0] = "IMMEDIATE";
	FocusMonitorDetectionMode[FocusMonitorDetectionMode["EVENTUAL"] = 1] = "EVENTUAL";
})(FocusMonitorDetectionMode || (FocusMonitorDetectionMode = {}));
var FOCUS_MONITOR_DEFAULT_OPTIONS = new InjectionToken("cdk-focus-monitor-default-options");
var captureEventListenerOptions = normalizePassiveListenerOptions({
	passive: true,
	capture: true
});
var FocusMonitor = class {
	constructor() {
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_platform", inject(Platform));
		_defineProperty(this, "_inputModalityDetector", inject(InputModalityDetector));
		_defineProperty(this, "_origin", null);
		_defineProperty(this, "_lastFocusOrigin", null);
		_defineProperty(this, "_windowFocused", false);
		_defineProperty(this, "_windowFocusTimeoutId", void 0);
		_defineProperty(this, "_originTimeoutId", void 0);
		_defineProperty(this, "_originFromTouchInteraction", false);
		_defineProperty(this, "_elementInfo", /* @__PURE__ */ new Map());
		_defineProperty(this, "_monitoredElementCount", 0);
		_defineProperty(this, "_rootNodeFocusListenerCount", /* @__PURE__ */ new Map());
		_defineProperty(this, "_detectionMode", void 0);
		_defineProperty(this, "_windowFocusListener", () => {
			this._windowFocused = true;
			this._windowFocusTimeoutId = setTimeout(() => this._windowFocused = false);
		});
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_stopInputModalityDetector", new Subject());
		_defineProperty(this, "_rootNodeFocusAndBlurListener", (event) => {
			const target = _getEventTarget(event);
			for (let element = target; element; element = element.parentElement) if (event.type === "focus") this._onFocus(event, element);
			else this._onBlur(event, element);
		});
		const options = inject(FOCUS_MONITOR_DEFAULT_OPTIONS, { optional: true });
		this._detectionMode = (options === null || options === void 0 ? void 0 : options.detectionMode) || FocusMonitorDetectionMode.IMMEDIATE;
	}
	monitor(element, checkChildren = false) {
		const nativeElement = coerceElement(element);
		if (!this._platform.isBrowser || nativeElement.nodeType !== 1) return of();
		const rootNode = _getShadowRoot(nativeElement) || this._document;
		const cachedInfo = this._elementInfo.get(nativeElement);
		if (cachedInfo) {
			if (checkChildren) cachedInfo.checkChildren = true;
			return cachedInfo.subject;
		}
		const info = {
			checkChildren,
			subject: new Subject(),
			rootNode
		};
		this._elementInfo.set(nativeElement, info);
		this._registerGlobalListeners(info);
		return info.subject;
	}
	stopMonitoring(element) {
		const nativeElement = coerceElement(element);
		const elementInfo = this._elementInfo.get(nativeElement);
		if (elementInfo) {
			elementInfo.subject.complete();
			this._setClasses(nativeElement);
			this._elementInfo.delete(nativeElement);
			this._removeGlobalListeners(elementInfo);
		}
	}
	focusVia(element, origin, options) {
		const nativeElement = coerceElement(element);
		if (nativeElement === this._document.activeElement) this._getClosestElementsInfo(nativeElement).forEach(([currentElement, info]) => this._originChanged(currentElement, origin, info));
		else {
			this._setOrigin(origin);
			if (typeof nativeElement.focus === "function") nativeElement.focus(options);
		}
	}
	ngOnDestroy() {
		this._elementInfo.forEach((_info, element) => this.stopMonitoring(element));
	}
	_getWindow() {
		return this._document.defaultView || window;
	}
	_getFocusOrigin(focusEventTarget) {
		if (this._origin) {
			if (this._originFromTouchInteraction) return this._shouldBeAttributedToTouch(focusEventTarget) ? "touch" : "program";
			else return this._origin;
		}
		if (this._windowFocused && this._lastFocusOrigin) return this._lastFocusOrigin;
		if (focusEventTarget && this._isLastInteractionFromInputLabel(focusEventTarget)) return "mouse";
		return "program";
	}
	_shouldBeAttributedToTouch(focusEventTarget) {
		return this._detectionMode === FocusMonitorDetectionMode.EVENTUAL || !!(focusEventTarget === null || focusEventTarget === void 0 ? void 0 : focusEventTarget.contains(this._inputModalityDetector._mostRecentTarget));
	}
	_setClasses(element, origin) {
		element.classList.toggle("cdk-focused", !!origin);
		element.classList.toggle("cdk-touch-focused", origin === "touch");
		element.classList.toggle("cdk-keyboard-focused", origin === "keyboard");
		element.classList.toggle("cdk-mouse-focused", origin === "mouse");
		element.classList.toggle("cdk-program-focused", origin === "program");
	}
	_setOrigin(origin, isFromInteraction = false) {
		this._ngZone.runOutsideAngular(() => {
			this._origin = origin;
			this._originFromTouchInteraction = origin === "touch" && isFromInteraction;
			if (this._detectionMode === FocusMonitorDetectionMode.IMMEDIATE) {
				clearTimeout(this._originTimeoutId);
				const ms = this._originFromTouchInteraction ? TOUCH_BUFFER_MS : 1;
				this._originTimeoutId = setTimeout(() => this._origin = null, ms);
			}
		});
	}
	_onFocus(event, element) {
		const elementInfo = this._elementInfo.get(element);
		const focusEventTarget = _getEventTarget(event);
		if (!elementInfo || !elementInfo.checkChildren && element !== focusEventTarget) return;
		this._originChanged(element, this._getFocusOrigin(focusEventTarget), elementInfo);
	}
	_onBlur(event, element) {
		const elementInfo = this._elementInfo.get(element);
		if (!elementInfo || elementInfo.checkChildren && event.relatedTarget instanceof Node && element.contains(event.relatedTarget)) return;
		this._setClasses(element);
		this._emitOrigin(elementInfo, null);
	}
	_emitOrigin(info, origin) {
		if (info.subject.observers.length) this._ngZone.run(() => info.subject.next(origin));
	}
	_registerGlobalListeners(elementInfo) {
		if (!this._platform.isBrowser) return;
		const rootNode = elementInfo.rootNode;
		const rootNodeFocusListeners = this._rootNodeFocusListenerCount.get(rootNode) || 0;
		if (!rootNodeFocusListeners) this._ngZone.runOutsideAngular(() => {
			rootNode.addEventListener("focus", this._rootNodeFocusAndBlurListener, captureEventListenerOptions);
			rootNode.addEventListener("blur", this._rootNodeFocusAndBlurListener, captureEventListenerOptions);
		});
		this._rootNodeFocusListenerCount.set(rootNode, rootNodeFocusListeners + 1);
		if (++this._monitoredElementCount === 1) {
			this._ngZone.runOutsideAngular(() => {
				this._getWindow().addEventListener("focus", this._windowFocusListener);
			});
			this._inputModalityDetector.modalityDetected.pipe(takeUntil(this._stopInputModalityDetector)).subscribe((modality) => {
				this._setOrigin(modality, true);
			});
		}
	}
	_removeGlobalListeners(elementInfo) {
		const rootNode = elementInfo.rootNode;
		if (this._rootNodeFocusListenerCount.has(rootNode)) {
			const rootNodeFocusListeners = this._rootNodeFocusListenerCount.get(rootNode);
			if (rootNodeFocusListeners > 1) this._rootNodeFocusListenerCount.set(rootNode, rootNodeFocusListeners - 1);
			else {
				rootNode.removeEventListener("focus", this._rootNodeFocusAndBlurListener, captureEventListenerOptions);
				rootNode.removeEventListener("blur", this._rootNodeFocusAndBlurListener, captureEventListenerOptions);
				this._rootNodeFocusListenerCount.delete(rootNode);
			}
		}
		if (!--this._monitoredElementCount) {
			this._getWindow().removeEventListener("focus", this._windowFocusListener);
			this._stopInputModalityDetector.next();
			clearTimeout(this._windowFocusTimeoutId);
			clearTimeout(this._originTimeoutId);
		}
	}
	_originChanged(element, origin, elementInfo) {
		this._setClasses(element, origin);
		this._emitOrigin(elementInfo, origin);
		this._lastFocusOrigin = origin;
	}
	_getClosestElementsInfo(element) {
		const results = [];
		this._elementInfo.forEach((info, currentElement) => {
			if (currentElement === element || info.checkChildren && currentElement.contains(element)) results.push([currentElement, info]);
		});
		return results;
	}
	_isLastInteractionFromInputLabel(focusEventTarget) {
		const { _mostRecentTarget: mostRecentTarget, mostRecentModality } = this._inputModalityDetector;
		if (mostRecentModality !== "mouse" || !mostRecentTarget || mostRecentTarget === focusEventTarget || focusEventTarget.nodeName !== "INPUT" && focusEventTarget.nodeName !== "TEXTAREA" || focusEventTarget.disabled) return false;
		const labels = focusEventTarget.labels;
		if (labels) {
			for (let i = 0; i < labels.length; i++) if (labels[i].contains(mostRecentTarget)) return true;
		}
		return false;
	}
};
_FocusMonitor = FocusMonitor;
_defineProperty(FocusMonitor, "ɵfac", function FocusMonitor_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _FocusMonitor)();
});
_defineProperty(FocusMonitor, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _FocusMonitor,
	factory: _FocusMonitor.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(FocusMonitor, [{ type: Service }], () => [], null);
})();
var CdkMonitorFocus = class {
	constructor() {
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "_focusMonitor", inject(FocusMonitor));
		_defineProperty(this, "_monitorSubscription", void 0);
		_defineProperty(this, "_focusOrigin", null);
		_defineProperty(this, "cdkFocusChange", new EventEmitter());
	}
	get focusOrigin() {
		return this._focusOrigin;
	}
	ngAfterViewInit() {
		const element = this._elementRef.nativeElement;
		this._monitorSubscription = this._focusMonitor.monitor(element, element.nodeType === 1 && element.hasAttribute("cdkMonitorSubtreeFocus")).subscribe((origin) => {
			this._focusOrigin = origin;
			this.cdkFocusChange.emit(origin);
		});
	}
	ngOnDestroy() {
		var _this$_monitorSubscri;
		this._focusMonitor.stopMonitoring(this._elementRef);
		(_this$_monitorSubscri = this._monitorSubscription) === null || _this$_monitorSubscri === void 0 || _this$_monitorSubscri.unsubscribe();
	}
};
_CdkMonitorFocus = CdkMonitorFocus;
_defineProperty(CdkMonitorFocus, "ɵfac", function CdkMonitorFocus_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _CdkMonitorFocus)();
});
_defineProperty(CdkMonitorFocus, "ɵdir", /*@__PURE__*/ ɵɵdefineDirective({
	type: _CdkMonitorFocus,
	selectors: [[
		"",
		"cdkMonitorElementFocus",
		""
	], [
		"",
		"cdkMonitorSubtreeFocus",
		""
	]],
	outputs: { cdkFocusChange: "cdkFocusChange" },
	exportAs: ["cdkMonitorFocus"]
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(CdkMonitorFocus, [{
		type: Directive,
		args: [{
			selector: "[cdkMonitorElementFocus], [cdkMonitorSubtreeFocus]",
			exportAs: "cdkMonitorFocus"
		}]
	}], null, { cdkFocusChange: [{ type: Output }] });
})();
// node_modules/@angular/cdk/fesm2022/observers.mjs
var _MutationObserverFactory;
var _ContentObserver;
var _CdkObserveContent;
var _ObserversModule;
function shouldIgnoreRecord(record) {
	if (record.type === "characterData" && record.target instanceof Comment) return true;
	if (record.type === "childList") {
		for (let i = 0; i < record.addedNodes.length; i++) if (!(record.addedNodes[i] instanceof Comment)) return false;
		for (let i = 0; i < record.removedNodes.length; i++) if (!(record.removedNodes[i] instanceof Comment)) return false;
		return true;
	}
	return false;
}
var MutationObserverFactory = class {
	create(callback) {
		return typeof MutationObserver === "undefined" ? null : new MutationObserver(callback);
	}
};
_MutationObserverFactory = MutationObserverFactory;
_defineProperty(MutationObserverFactory, "ɵfac", function MutationObserverFactory_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _MutationObserverFactory)();
});
_defineProperty(MutationObserverFactory, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _MutationObserverFactory,
	factory: _MutationObserverFactory.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(MutationObserverFactory, [{ type: Service }], null, null);
})();
var ContentObserver = class {
	constructor() {
		_defineProperty(this, "_mutationObserverFactory", inject(MutationObserverFactory));
		_defineProperty(this, "_observedElements", /* @__PURE__ */ new Map());
		_defineProperty(this, "_ngZone", inject(NgZone));
	}
	ngOnDestroy() {
		this._observedElements.forEach((_, element) => this._cleanupObserver(element));
	}
	observe(elementOrRef) {
		const element = coerceElement(elementOrRef);
		return new Observable((observer) => {
			const subscription = this._observeElement(element).pipe(map((records) => records.filter((record) => !shouldIgnoreRecord(record))), filter((records) => !!records.length)).subscribe((records) => {
				this._ngZone.run(() => {
					observer.next(records);
				});
			});
			return () => {
				subscription.unsubscribe();
				this._unobserveElement(element);
			};
		});
	}
	_observeElement(element) {
		return this._ngZone.runOutsideAngular(() => {
			if (!this._observedElements.has(element)) {
				const stream = new Subject();
				const observer = this._mutationObserverFactory.create((mutations) => stream.next(mutations));
				if (observer) observer.observe(element, {
					characterData: true,
					childList: true,
					subtree: true
				});
				this._observedElements.set(element, {
					observer,
					stream,
					count: 1
				});
			} else this._observedElements.get(element).count++;
			return this._observedElements.get(element).stream;
		});
	}
	_unobserveElement(element) {
		if (this._observedElements.has(element)) {
			this._observedElements.get(element).count--;
			if (!this._observedElements.get(element).count) this._cleanupObserver(element);
		}
	}
	_cleanupObserver(element) {
		if (this._observedElements.has(element)) {
			const { observer, stream } = this._observedElements.get(element);
			if (observer) observer.disconnect();
			stream.complete();
			this._observedElements.delete(element);
		}
	}
};
_ContentObserver = ContentObserver;
_defineProperty(ContentObserver, "ɵfac", function ContentObserver_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _ContentObserver)();
});
_defineProperty(ContentObserver, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _ContentObserver,
	factory: _ContentObserver.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(ContentObserver, [{ type: Service }], null, null);
})();
var CdkObserveContent = class {
	constructor() {
		_defineProperty(this, "_contentObserver", inject(ContentObserver));
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "event", new EventEmitter());
		_defineProperty(this, "_disabled", false);
		_defineProperty(this, "_debounce", void 0);
		_defineProperty(this, "_currentSubscription", null);
	}
	get disabled() {
		return this._disabled;
	}
	set disabled(value) {
		this._disabled = value;
		this._disabled ? this._unsubscribe() : this._subscribe();
	}
	get debounce() {
		return this._debounce;
	}
	set debounce(value) {
		this._debounce = coerceNumberProperty(value);
		this._subscribe();
	}
	ngAfterContentInit() {
		if (!this._currentSubscription && !this.disabled) this._subscribe();
	}
	ngOnDestroy() {
		this._unsubscribe();
	}
	_subscribe() {
		this._unsubscribe();
		const stream = this._contentObserver.observe(this._elementRef);
		this._currentSubscription = (this.debounce ? stream.pipe(debounceTime(this.debounce)) : stream).subscribe(this.event);
	}
	_unsubscribe() {
		var _this$_currentSubscri;
		(_this$_currentSubscri = this._currentSubscription) === null || _this$_currentSubscri === void 0 || _this$_currentSubscri.unsubscribe();
	}
};
_CdkObserveContent = CdkObserveContent;
_defineProperty(CdkObserveContent, "ɵfac", function CdkObserveContent_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _CdkObserveContent)();
});
_defineProperty(CdkObserveContent, "ɵdir", /*@__PURE__*/ ɵɵdefineDirective({
	type: _CdkObserveContent,
	selectors: [[
		"",
		"cdkObserveContent",
		""
	]],
	inputs: {
		disabled: [
			2,
			"cdkObserveContentDisabled",
			"disabled",
			booleanAttribute
		],
		debounce: "debounce"
	},
	outputs: { event: "cdkObserveContent" },
	exportAs: ["cdkObserveContent"]
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(CdkObserveContent, [{
		type: Directive,
		args: [{
			selector: "[cdkObserveContent]",
			exportAs: "cdkObserveContent"
		}]
	}], null, {
		event: [{
			type: Output,
			args: ["cdkObserveContent"]
		}],
		disabled: [{
			type: Input,
			args: [{
				alias: "cdkObserveContentDisabled",
				transform: booleanAttribute
			}]
		}],
		debounce: [{ type: Input }]
	});
})();
var ObserversModule = class {};
_ObserversModule = ObserversModule;
_defineProperty(ObserversModule, "ɵfac", function ObserversModule_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _ObserversModule)();
});
_defineProperty(ObserversModule, "ɵmod", /*@__PURE__*/ ɵɵdefineNgModule({
	type: _ObserversModule,
	imports: [CdkObserveContent],
	exports: [CdkObserveContent]
}));
_defineProperty(ObserversModule, "ɵinj", /*@__PURE__*/ ɵɵdefineInjector({ providers: [MutationObserverFactory] }));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(ObserversModule, [{
		type: NgModule,
		args: [{
			imports: [CdkObserveContent],
			exports: [CdkObserveContent],
			providers: [MutationObserverFactory]
		}]
	}], null, null);
})();
// node_modules/@angular/cdk/fesm2022/_a11y-module-chunk.mjs
var _InteractivityChecker;
var _FocusTrapFactory;
var _CdkTrapFocus;
var _LiveAnnouncer;
var _CdkAriaLive;
var _HighContrastModeDetector;
var _A11yModule;
var InteractivityChecker = class {
	constructor() {
		_defineProperty(this, "_platform", inject(Platform));
	}
	isDisabled(element) {
		return element.hasAttribute("disabled");
	}
	isVisible(element) {
		return hasGeometry(element) && getComputedStyle(element).visibility === "visible";
	}
	isTabbable(element) {
		if (!this._platform.isBrowser) return false;
		const frameElement = getFrameElement(getWindow(element));
		if (frameElement) {
			if (getTabIndexValue(frameElement) === -1) return false;
			if (!this.isVisible(frameElement)) return false;
		}
		let nodeName = element.nodeName.toLowerCase();
		let tabIndexValue = getTabIndexValue(element);
		if (element.hasAttribute("contenteditable")) return tabIndexValue !== -1;
		if (nodeName === "iframe" || nodeName === "object") return false;
		if (this._platform.WEBKIT && this._platform.IOS && !isPotentiallyTabbableIOS(element)) return false;
		if (nodeName === "audio") {
			if (!element.hasAttribute("controls")) return false;
			return tabIndexValue !== -1;
		}
		if (nodeName === "video") {
			if (tabIndexValue === -1) return false;
			if (tabIndexValue !== null) return true;
			return this._platform.FIREFOX || element.hasAttribute("controls");
		}
		return element.tabIndex >= 0;
	}
	isFocusable(element, config) {
		var _element$closest;
		return isPotentiallyFocusable(element) && !this.isDisabled(element) && ((config === null || config === void 0 ? void 0 : config.ignoreInert) || !((_element$closest = element.closest) === null || _element$closest === void 0 ? void 0 : _element$closest.call(element, "[inert]"))) && ((config === null || config === void 0 ? void 0 : config.ignoreVisibility) || this.isVisible(element));
	}
};
_InteractivityChecker = InteractivityChecker;
_defineProperty(InteractivityChecker, "ɵfac", function InteractivityChecker_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _InteractivityChecker)();
});
_defineProperty(InteractivityChecker, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _InteractivityChecker,
	factory: _InteractivityChecker.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(InteractivityChecker, [{ type: Service }], null, null);
})();
function getFrameElement(window) {
	try {
		return window.frameElement;
	} catch (_unused) {
		return null;
	}
}
function hasGeometry(element) {
	return !!(element.offsetWidth || element.offsetHeight || typeof element.getClientRects === "function" && element.getClientRects().length);
}
function isNativeFormElement(element) {
	let nodeName = element.nodeName.toLowerCase();
	return nodeName === "input" || nodeName === "select" || nodeName === "button" || nodeName === "textarea";
}
function isHiddenInput(element) {
	return isInputElement(element) && element.type == "hidden";
}
function isAnchorWithHref(element) {
	return isAnchorElement(element) && element.hasAttribute("href");
}
function isInputElement(element) {
	return element.nodeName.toLowerCase() == "input";
}
function isAnchorElement(element) {
	return element.nodeName.toLowerCase() == "a";
}
function hasValidTabIndex(element) {
	if (!element.hasAttribute("tabindex") || element.tabIndex === void 0) return false;
	let tabIndex = element.getAttribute("tabindex");
	return !!(tabIndex && !isNaN(parseInt(tabIndex, 10)));
}
function getTabIndexValue(element) {
	if (!hasValidTabIndex(element)) return null;
	const tabIndex = parseInt(element.getAttribute("tabindex") || "", 10);
	return isNaN(tabIndex) ? -1 : tabIndex;
}
function isPotentiallyTabbableIOS(element) {
	let nodeName = element.nodeName.toLowerCase();
	let inputType = nodeName === "input" && element.type;
	return inputType === "text" || inputType === "password" || nodeName === "select" || nodeName === "textarea";
}
function isPotentiallyFocusable(element) {
	if (isHiddenInput(element)) return false;
	return isNativeFormElement(element) || isAnchorWithHref(element) || element.hasAttribute("contenteditable") || hasValidTabIndex(element);
}
function getWindow(node) {
	return node.ownerDocument && node.ownerDocument.defaultView || window;
}
var FocusTrap = class {
	get enabled() {
		return this._enabled;
	}
	set enabled(value) {
		this._enabled = value;
		if (this._startAnchor && this._endAnchor) {
			this._toggleAnchorTabIndex(value, this._startAnchor);
			this._toggleAnchorTabIndex(value, this._endAnchor);
		}
	}
	constructor(_element, _checker, _ngZone, _document, deferAnchors = false, _injector) {
		_defineProperty(this, "_element", void 0);
		_defineProperty(this, "_checker", void 0);
		_defineProperty(this, "_ngZone", void 0);
		_defineProperty(this, "_document", void 0);
		_defineProperty(this, "_injector", void 0);
		_defineProperty(this, "_startAnchor", null);
		_defineProperty(this, "_endAnchor", null);
		_defineProperty(this, "_hasAttached", false);
		_defineProperty(this, "startAnchorListener", () => {
			if (!this.focusLastTabbableElement() && this._checker.isFocusable(this._element)) this._element.focus();
		});
		_defineProperty(this, "endAnchorListener", () => {
			if (!this.focusFirstTabbableElement() && this._checker.isFocusable(this._element)) this._element.focus();
		});
		_defineProperty(this, "_enabled", true);
		this._element = _element;
		this._checker = _checker;
		this._ngZone = _ngZone;
		this._document = _document;
		this._injector = _injector;
		if (!deferAnchors) this.attachAnchors();
	}
	destroy() {
		const startAnchor = this._startAnchor;
		const endAnchor = this._endAnchor;
		if (startAnchor) {
			startAnchor.removeEventListener("focus", this.startAnchorListener);
			startAnchor.remove();
		}
		if (endAnchor) {
			endAnchor.removeEventListener("focus", this.endAnchorListener);
			endAnchor.remove();
		}
		this._startAnchor = this._endAnchor = null;
		this._hasAttached = false;
	}
	attachAnchors() {
		if (this._hasAttached) return true;
		this._ngZone.runOutsideAngular(() => {
			if (!this._startAnchor) {
				this._startAnchor = this._createAnchor();
				this._startAnchor.addEventListener("focus", this.startAnchorListener);
			}
			if (!this._endAnchor) {
				this._endAnchor = this._createAnchor();
				this._endAnchor.addEventListener("focus", this.endAnchorListener);
			}
		});
		if (this._element.parentNode) {
			this._element.parentNode.insertBefore(this._startAnchor, this._element);
			this._element.parentNode.insertBefore(this._endAnchor, this._element.nextSibling);
			this._hasAttached = true;
		}
		return this._hasAttached;
	}
	focusInitialElementWhenReady(options) {
		return new Promise((resolve) => {
			this._executeOnStable(() => resolve(this.focusInitialElement(options)));
		});
	}
	focusFirstTabbableElementWhenReady(options) {
		return new Promise((resolve) => {
			this._executeOnStable(() => resolve(this.focusFirstTabbableElement(options)));
		});
	}
	focusLastTabbableElementWhenReady(options) {
		return new Promise((resolve) => {
			this._executeOnStable(() => resolve(this.focusLastTabbableElement(options)));
		});
	}
	_getRegionBoundary(bound) {
		const markers = this._element.querySelectorAll(`[cdk-focus-region-${bound}], [cdkFocusRegion${bound}], [cdk-focus-${bound}]`);
		if (typeof ngDevMode === "undefined" || ngDevMode) {
			for (let i = 0; i < markers.length; i++) if (markers[i].hasAttribute(`cdk-focus-${bound}`)) console.warn(`Found use of deprecated attribute 'cdk-focus-${bound}', use 'cdkFocusRegion${bound}' instead. The deprecated attribute will be removed in 8.0.0.`, markers[i]);
			else if (markers[i].hasAttribute(`cdk-focus-region-${bound}`)) console.warn(`Found use of deprecated attribute 'cdk-focus-region-${bound}', use 'cdkFocusRegion${bound}' instead. The deprecated attribute will be removed in 8.0.0.`, markers[i]);
		}
		if (bound == "start") return markers.length ? markers[0] : this._getFirstTabbableElement(this._element);
		return markers.length ? markers[markers.length - 1] : this._getLastTabbableElement(this._element);
	}
	focusInitialElement(options) {
		const redirectToElement = this._element.querySelector("[cdk-focus-initial], [cdkFocusInitial]");
		if (redirectToElement) {
			if ((typeof ngDevMode === "undefined" || ngDevMode) && redirectToElement.hasAttribute(`cdk-focus-initial`)) console.warn("Found use of deprecated attribute 'cdk-focus-initial', use 'cdkFocusInitial' instead. The deprecated attribute will be removed in 8.0.0", redirectToElement);
			if ((typeof ngDevMode === "undefined" || ngDevMode) && !this._checker.isFocusable(redirectToElement)) console.warn(`Element matching '[cdkFocusInitial]' is not focusable.`, redirectToElement);
			if (!this._checker.isFocusable(redirectToElement)) {
				const focusableChild = this._getFirstTabbableElement(redirectToElement);
				focusableChild === null || focusableChild === void 0 || focusableChild.focus(options);
				return !!focusableChild;
			}
			redirectToElement.focus(options);
			return true;
		}
		return this.focusFirstTabbableElement(options);
	}
	focusFirstTabbableElement(options) {
		const redirectToElement = this._getRegionBoundary("start");
		if (redirectToElement) redirectToElement.focus(options);
		return !!redirectToElement;
	}
	focusLastTabbableElement(options) {
		const redirectToElement = this._getRegionBoundary("end");
		if (redirectToElement) redirectToElement.focus(options);
		return !!redirectToElement;
	}
	hasAttached() {
		return this._hasAttached;
	}
	_getFirstTabbableElement(root) {
		if (this._checker.isFocusable(root) && this._checker.isTabbable(root)) return root;
		const children = root.children;
		for (let i = 0; i < children.length; i++) {
			const tabbableChild = children[i].nodeType === this._document.ELEMENT_NODE ? this._getFirstTabbableElement(children[i]) : null;
			if (tabbableChild) return tabbableChild;
		}
		return null;
	}
	_getLastTabbableElement(root) {
		if (this._checker.isFocusable(root) && this._checker.isTabbable(root)) return root;
		const children = root.children;
		for (let i = children.length - 1; i >= 0; i--) {
			const tabbableChild = children[i].nodeType === this._document.ELEMENT_NODE ? this._getLastTabbableElement(children[i]) : null;
			if (tabbableChild) return tabbableChild;
		}
		return null;
	}
	_createAnchor() {
		const anchor = this._document.createElement("div");
		this._toggleAnchorTabIndex(this._enabled, anchor);
		anchor.classList.add("cdk-visually-hidden");
		anchor.classList.add("cdk-focus-trap-anchor");
		anchor.setAttribute("aria-hidden", "true");
		return anchor;
	}
	_toggleAnchorTabIndex(isEnabled, anchor) {
		isEnabled ? anchor.setAttribute("tabindex", "0") : anchor.removeAttribute("tabindex");
	}
	toggleAnchors(enabled) {
		if (this._startAnchor && this._endAnchor) {
			this._toggleAnchorTabIndex(enabled, this._startAnchor);
			this._toggleAnchorTabIndex(enabled, this._endAnchor);
		}
	}
	_executeOnStable(fn) {
		afterNextRender(fn, { injector: this._injector });
	}
};
var FocusTrapFactory = class {
	constructor() {
		_defineProperty(this, "_checker", inject(InteractivityChecker));
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_injector", inject(Injector));
		inject(_CdkPrivateStyleLoader).load(_VisuallyHiddenLoader);
	}
	create(element, deferCaptureElements = false) {
		return new FocusTrap(element, this._checker, this._ngZone, this._document, deferCaptureElements, this._injector);
	}
};
_FocusTrapFactory = FocusTrapFactory;
_defineProperty(FocusTrapFactory, "ɵfac", function FocusTrapFactory_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _FocusTrapFactory)();
});
_defineProperty(FocusTrapFactory, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _FocusTrapFactory,
	factory: _FocusTrapFactory.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(FocusTrapFactory, [{ type: Service }], () => [], null);
})();
var CdkTrapFocus = class {
	get enabled() {
		var _this$focusTrap;
		return ((_this$focusTrap = this.focusTrap) === null || _this$focusTrap === void 0 ? void 0 : _this$focusTrap.enabled) || false;
	}
	set enabled(value) {
		if (this.focusTrap) this.focusTrap.enabled = value;
	}
	constructor() {
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "_focusTrapFactory", inject(FocusTrapFactory));
		_defineProperty(this, "focusTrap", void 0);
		_defineProperty(this, "_previouslyFocusedElement", null);
		_defineProperty(this, "autoCapture", false);
		if (inject(Platform).isBrowser) this.focusTrap = this._focusTrapFactory.create(this._elementRef.nativeElement, true);
	}
	ngOnDestroy() {
		var _this$focusTrap2;
		(_this$focusTrap2 = this.focusTrap) === null || _this$focusTrap2 === void 0 || _this$focusTrap2.destroy();
		if (this._previouslyFocusedElement) {
			this._previouslyFocusedElement.focus();
			this._previouslyFocusedElement = null;
		}
	}
	ngAfterContentInit() {
		var _this$focusTrap3;
		(_this$focusTrap3 = this.focusTrap) === null || _this$focusTrap3 === void 0 || _this$focusTrap3.attachAnchors();
		if (this.autoCapture) this._captureFocus();
	}
	ngDoCheck() {
		if (this.focusTrap && !this.focusTrap.hasAttached()) this.focusTrap.attachAnchors();
	}
	ngOnChanges(changes) {
		var _this$focusTrap4;
		const autoCaptureChange = changes["autoCapture"];
		if (autoCaptureChange && !autoCaptureChange.firstChange && this.autoCapture && ((_this$focusTrap4 = this.focusTrap) === null || _this$focusTrap4 === void 0 ? void 0 : _this$focusTrap4.hasAttached())) this._captureFocus();
	}
	_captureFocus() {
		var _this$focusTrap5;
		this._previouslyFocusedElement = _getFocusedElementPierceShadowDom();
		(_this$focusTrap5 = this.focusTrap) === null || _this$focusTrap5 === void 0 || _this$focusTrap5.focusInitialElementWhenReady();
	}
};
_CdkTrapFocus = CdkTrapFocus;
_defineProperty(CdkTrapFocus, "ɵfac", function CdkTrapFocus_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _CdkTrapFocus)();
});
_defineProperty(CdkTrapFocus, "ɵdir", /*@__PURE__*/ ɵɵdefineDirective({
	type: _CdkTrapFocus,
	selectors: [[
		"",
		"cdkTrapFocus",
		""
	]],
	inputs: {
		enabled: [
			2,
			"cdkTrapFocus",
			"enabled",
			booleanAttribute
		],
		autoCapture: [
			2,
			"cdkTrapFocusAutoCapture",
			"autoCapture",
			booleanAttribute
		]
	},
	exportAs: ["cdkTrapFocus"],
	features: [ɵɵNgOnChangesFeature]
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(CdkTrapFocus, [{
		type: Directive,
		args: [{
			selector: "[cdkTrapFocus]",
			exportAs: "cdkTrapFocus"
		}]
	}], () => [], {
		enabled: [{
			type: Input,
			args: [{
				alias: "cdkTrapFocus",
				transform: booleanAttribute
			}]
		}],
		autoCapture: [{
			type: Input,
			args: [{
				alias: "cdkTrapFocusAutoCapture",
				transform: booleanAttribute
			}]
		}]
	});
})();
var LIVE_ANNOUNCER_ELEMENT_TOKEN = new InjectionToken("liveAnnouncerElement", {
	providedIn: "root",
	factory: () => null
});
var LIVE_ANNOUNCER_DEFAULT_OPTIONS = new InjectionToken("LIVE_ANNOUNCER_DEFAULT_OPTIONS");
var uniqueIds = 0;
var LiveAnnouncer = class {
	constructor() {
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_defaultOptions", inject(LIVE_ANNOUNCER_DEFAULT_OPTIONS, { optional: true }));
		_defineProperty(this, "_liveElement", void 0);
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_sanitizer", inject(DomSanitizer));
		_defineProperty(this, "_previousTimeout", void 0);
		_defineProperty(this, "_currentPromise", void 0);
		_defineProperty(this, "_currentResolve", void 0);
		const elementToken = inject(LIVE_ANNOUNCER_ELEMENT_TOKEN, { optional: true });
		this._liveElement = elementToken || this._createLiveElement();
	}
	announce(message, ...args) {
		const defaultOptions = this._defaultOptions;
		let politeness;
		let duration;
		if (args.length === 1 && typeof args[0] === "number") duration = args[0];
		else [politeness, duration] = args;
		this.clear();
		clearTimeout(this._previousTimeout);
		if (!politeness) politeness = defaultOptions && defaultOptions.politeness ? defaultOptions.politeness : "polite";
		if (duration == null && defaultOptions) duration = defaultOptions.duration;
		this._liveElement.setAttribute("aria-live", politeness);
		if (this._liveElement.id) this._exposeAnnouncerToModals(this._liveElement.id);
		return this._ngZone.runOutsideAngular(() => {
			if (!this._currentPromise) this._currentPromise = new Promise((resolve) => this._currentResolve = resolve);
			clearTimeout(this._previousTimeout);
			this._previousTimeout = setTimeout(() => {
				var _this$_currentResolve;
				if (!message || typeof message === "string") this._liveElement.textContent = message;
				else _setInnerHtml(this._liveElement, message, this._sanitizer);
				if (typeof duration === "number") this._previousTimeout = setTimeout(() => this.clear(), duration);
				(_this$_currentResolve = this._currentResolve) === null || _this$_currentResolve === void 0 || _this$_currentResolve.call(this);
				this._currentPromise = this._currentResolve = void 0;
			}, 100);
			return this._currentPromise;
		});
	}
	clear() {
		if (this._liveElement) this._liveElement.textContent = "";
	}
	ngOnDestroy() {
		var _this$_liveElement, _this$_currentResolve2;
		clearTimeout(this._previousTimeout);
		(_this$_liveElement = this._liveElement) === null || _this$_liveElement === void 0 || _this$_liveElement.remove();
		this._liveElement = null;
		(_this$_currentResolve2 = this._currentResolve) === null || _this$_currentResolve2 === void 0 || _this$_currentResolve2.call(this);
		this._currentPromise = this._currentResolve = void 0;
	}
	_createLiveElement() {
		const elementClass = "cdk-live-announcer-element";
		const previousElements = this._document.getElementsByClassName(elementClass);
		const liveEl = this._document.createElement("div");
		for (let i = 0; i < previousElements.length; i++) previousElements[i].remove();
		liveEl.classList.add(elementClass);
		liveEl.classList.add("cdk-visually-hidden");
		liveEl.setAttribute("aria-atomic", "true");
		liveEl.setAttribute("aria-live", "polite");
		liveEl.id = `cdk-live-announcer-${uniqueIds++}`;
		this._document.body.appendChild(liveEl);
		return liveEl;
	}
	_exposeAnnouncerToModals(id) {
		const modals = this._document.querySelectorAll("body > .cdk-overlay-container [aria-modal=\"true\"]");
		for (let i = 0; i < modals.length; i++) {
			const modal = modals[i];
			const ariaOwns = modal.getAttribute("aria-owns");
			if (!ariaOwns) modal.setAttribute("aria-owns", id);
			else if (ariaOwns.indexOf(id) === -1) modal.setAttribute("aria-owns", ariaOwns + " " + id);
		}
	}
};
_LiveAnnouncer = LiveAnnouncer;
_defineProperty(LiveAnnouncer, "ɵfac", function LiveAnnouncer_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _LiveAnnouncer)();
});
_defineProperty(LiveAnnouncer, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _LiveAnnouncer,
	factory: _LiveAnnouncer.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(LiveAnnouncer, [{ type: Service }], () => [], null);
})();
var CdkAriaLive = class {
	get politeness() {
		return this._politeness;
	}
	set politeness(value) {
		this._politeness = value === "off" || value === "assertive" ? value : "polite";
		if (this._politeness === "off") {
			if (this._subscription) {
				this._subscription.unsubscribe();
				this._subscription = void 0;
			}
		} else if (!this._subscription) this._subscription = this._ngZone.runOutsideAngular(() => {
			return this._contentObserver.observe(this._elementRef).subscribe(() => {
				const elementText = this._elementRef.nativeElement.textContent;
				if (elementText !== this._previousAnnouncedText) {
					this._liveAnnouncer.announce(elementText, this._politeness, this.duration);
					this._previousAnnouncedText = elementText;
				}
			});
		});
	}
	constructor() {
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "_liveAnnouncer", inject(LiveAnnouncer));
		_defineProperty(this, "_contentObserver", inject(ContentObserver));
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_politeness", "polite");
		_defineProperty(this, "duration", void 0);
		_defineProperty(this, "_previousAnnouncedText", void 0);
		_defineProperty(this, "_subscription", void 0);
		inject(_CdkPrivateStyleLoader).load(_VisuallyHiddenLoader);
	}
	ngOnDestroy() {
		var _this$_subscription;
		(_this$_subscription = this._subscription) === null || _this$_subscription === void 0 || _this$_subscription.unsubscribe();
	}
};
_CdkAriaLive = CdkAriaLive;
_defineProperty(CdkAriaLive, "ɵfac", function CdkAriaLive_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _CdkAriaLive)();
});
_defineProperty(CdkAriaLive, "ɵdir", /*@__PURE__*/ ɵɵdefineDirective({
	type: _CdkAriaLive,
	selectors: [[
		"",
		"cdkAriaLive",
		""
	]],
	inputs: {
		politeness: [
			0,
			"cdkAriaLive",
			"politeness"
		],
		duration: [
			0,
			"cdkAriaLiveDuration",
			"duration"
		]
	},
	exportAs: ["cdkAriaLive"]
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(CdkAriaLive, [{
		type: Directive,
		args: [{
			selector: "[cdkAriaLive]",
			exportAs: "cdkAriaLive"
		}]
	}], () => [], {
		politeness: [{
			type: Input,
			args: ["cdkAriaLive"]
		}],
		duration: [{
			type: Input,
			args: ["cdkAriaLiveDuration"]
		}]
	});
})();
var HighContrastMode;
(function(HighContrastMode) {
	HighContrastMode[HighContrastMode["NONE"] = 0] = "NONE";
	HighContrastMode[HighContrastMode["BLACK_ON_WHITE"] = 1] = "BLACK_ON_WHITE";
	HighContrastMode[HighContrastMode["WHITE_ON_BLACK"] = 2] = "WHITE_ON_BLACK";
})(HighContrastMode || (HighContrastMode = {}));
var BLACK_ON_WHITE_CSS_CLASS = "cdk-high-contrast-black-on-white";
var WHITE_ON_BLACK_CSS_CLASS = "cdk-high-contrast-white-on-black";
var HIGH_CONTRAST_MODE_ACTIVE_CSS_CLASS = "cdk-high-contrast-active";
var HighContrastModeDetector = class {
	constructor() {
		_defineProperty(this, "_platform", inject(Platform));
		_defineProperty(this, "_hasCheckedHighContrastMode", false);
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_breakpointSubscription", void 0);
		this._breakpointSubscription = inject(BreakpointObserver).observe("(forced-colors: active)").subscribe(() => {
			if (this._hasCheckedHighContrastMode) {
				this._hasCheckedHighContrastMode = false;
				this._applyBodyHighContrastModeCssClasses();
			}
		});
	}
	getHighContrastMode() {
		if (!this._platform.isBrowser) return HighContrastMode.NONE;
		const testElement = this._document.createElement("div");
		testElement.style.backgroundColor = "rgb(1,2,3)";
		testElement.style.position = "absolute";
		this._document.body.appendChild(testElement);
		const documentWindow = this._document.defaultView || window;
		const computedStyle = documentWindow && documentWindow.getComputedStyle ? documentWindow.getComputedStyle(testElement) : null;
		const computedColor = (computedStyle && computedStyle.backgroundColor || "").replace(/ /g, "");
		testElement.remove();
		switch (computedColor) {
			case "rgb(0,0,0)":
			case "rgb(45,50,54)":
			case "rgb(32,32,32)": return HighContrastMode.WHITE_ON_BLACK;
			case "rgb(255,255,255)":
			case "rgb(255,250,239)": return HighContrastMode.BLACK_ON_WHITE;
		}
		return HighContrastMode.NONE;
	}
	ngOnDestroy() {
		this._breakpointSubscription.unsubscribe();
	}
	_applyBodyHighContrastModeCssClasses() {
		if (!this._hasCheckedHighContrastMode && this._platform.isBrowser && this._document.body) {
			const bodyClasses = this._document.body.classList;
			bodyClasses.remove(HIGH_CONTRAST_MODE_ACTIVE_CSS_CLASS, BLACK_ON_WHITE_CSS_CLASS, WHITE_ON_BLACK_CSS_CLASS);
			this._hasCheckedHighContrastMode = true;
			const mode = this.getHighContrastMode();
			if (mode === HighContrastMode.BLACK_ON_WHITE) bodyClasses.add(HIGH_CONTRAST_MODE_ACTIVE_CSS_CLASS, BLACK_ON_WHITE_CSS_CLASS);
			else if (mode === HighContrastMode.WHITE_ON_BLACK) bodyClasses.add(HIGH_CONTRAST_MODE_ACTIVE_CSS_CLASS, WHITE_ON_BLACK_CSS_CLASS);
		}
	}
};
_HighContrastModeDetector = HighContrastModeDetector;
_defineProperty(HighContrastModeDetector, "ɵfac", function HighContrastModeDetector_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _HighContrastModeDetector)();
});
_defineProperty(HighContrastModeDetector, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _HighContrastModeDetector,
	factory: _HighContrastModeDetector.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(HighContrastModeDetector, [{ type: Service }], () => [], null);
})();
var A11yModule = class {
	constructor() {
		inject(HighContrastModeDetector)._applyBodyHighContrastModeCssClasses();
	}
};
_A11yModule = A11yModule;
_defineProperty(A11yModule, "ɵfac", function A11yModule_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _A11yModule)();
});
_defineProperty(A11yModule, "ɵmod", /*@__PURE__*/ ɵɵdefineNgModule({
	type: _A11yModule,
	imports: [
		ObserversModule,
		CdkAriaLive,
		CdkTrapFocus,
		CdkMonitorFocus
	],
	exports: [
		CdkAriaLive,
		CdkTrapFocus,
		CdkMonitorFocus
	]
}));
_defineProperty(A11yModule, "ɵinj", /*@__PURE__*/ ɵɵdefineInjector({ imports: [ObserversModule] }));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(A11yModule, [{
		type: NgModule,
		args: [{
			imports: [
				ObserversModule,
				CdkAriaLive,
				CdkTrapFocus,
				CdkMonitorFocus
			],
			exports: [
				CdkAriaLive,
				CdkTrapFocus,
				CdkMonitorFocus
			]
		}]
	}], () => [], null);
})();
// node_modules/@angular/cdk/fesm2022/a11y.mjs
var _AriaDescriber;
var _FocusTrapManager;
var _ConfigurableFocusTrapFactory;
var ID_DELIMITER = " ";
function addAriaReferencedId(el, attr, id) {
	const ids = getAriaReferenceIds(el, attr);
	id = id.trim();
	if (ids.some((existingId) => existingId.trim() === id)) return;
	ids.push(id);
	el.setAttribute(attr, ids.join(ID_DELIMITER));
}
function removeAriaReferencedId(el, attr, id) {
	const ids = getAriaReferenceIds(el, attr);
	id = id.trim();
	const filteredIds = ids.filter((val) => val !== id);
	if (filteredIds.length) el.setAttribute(attr, filteredIds.join(ID_DELIMITER));
	else el.removeAttribute(attr);
}
function getAriaReferenceIds(el, attr) {
	var _attrValue$match;
	const attrValue = el.getAttribute(attr);
	return (_attrValue$match = attrValue === null || attrValue === void 0 ? void 0 : attrValue.match(/\S+/g)) !== null && _attrValue$match !== void 0 ? _attrValue$match : [];
}
var CDK_DESCRIBEDBY_ID_PREFIX = "cdk-describedby-message";
var CDK_DESCRIBEDBY_HOST_ATTRIBUTE = "cdk-describedby-host";
var nextId = 0;
var AriaDescriber = class {
	constructor() {
		_defineProperty(this, "_platform", inject(Platform));
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_messageRegistry", /* @__PURE__ */ new Map());
		_defineProperty(this, "_messagesContainer", null);
		_defineProperty(this, "_id", `${nextId++}`);
		inject(_CdkPrivateStyleLoader).load(_VisuallyHiddenLoader);
		this._id = inject(APP_ID) + "-" + nextId++;
	}
	describe(hostElement, message, role) {
		if (!this._canBeDescribed(hostElement, message)) return;
		const key = getKey(message, role);
		if (typeof message !== "string") {
			setMessageId(message, this._id);
			this._messageRegistry.set(key, {
				messageElement: message,
				referenceCount: 0
			});
		} else if (!this._messageRegistry.has(key)) this._createMessageElement(message, role);
		if (!this._isElementDescribedByMessage(hostElement, key)) this._addMessageReference(hostElement, key);
	}
	removeDescription(hostElement, message, role) {
		var _this$_messagesContai;
		if (!message || !this._isElementNode(hostElement)) return;
		const key = getKey(message, role);
		if (this._isElementDescribedByMessage(hostElement, key)) this._removeMessageReference(hostElement, key);
		if (typeof message === "string") {
			const registeredMessage = this._messageRegistry.get(key);
			if (registeredMessage && registeredMessage.referenceCount === 0) this._deleteMessageElement(key);
		}
		if (((_this$_messagesContai = this._messagesContainer) === null || _this$_messagesContai === void 0 ? void 0 : _this$_messagesContai.childNodes.length) === 0) {
			this._messagesContainer.remove();
			this._messagesContainer = null;
		}
	}
	ngOnDestroy() {
		var _this$_messagesContai2;
		const describedElements = this._document.querySelectorAll(`[${CDK_DESCRIBEDBY_HOST_ATTRIBUTE}="${this._id}"]`);
		for (let i = 0; i < describedElements.length; i++) {
			this._removeCdkDescribedByReferenceIds(describedElements[i]);
			describedElements[i].removeAttribute(CDK_DESCRIBEDBY_HOST_ATTRIBUTE);
		}
		(_this$_messagesContai2 = this._messagesContainer) === null || _this$_messagesContai2 === void 0 || _this$_messagesContai2.remove();
		this._messagesContainer = null;
		this._messageRegistry.clear();
	}
	_createMessageElement(message, role) {
		const messageElement = this._document.createElement("div");
		setMessageId(messageElement, this._id);
		messageElement.textContent = message;
		if (role) messageElement.setAttribute("role", role);
		this._createMessagesContainer();
		this._messagesContainer.appendChild(messageElement);
		this._messageRegistry.set(getKey(message, role), {
			messageElement,
			referenceCount: 0
		});
	}
	_deleteMessageElement(key) {
		var _this$_messageRegistr;
		(_this$_messageRegistr = this._messageRegistry.get(key)) === null || _this$_messageRegistr === void 0 || (_this$_messageRegistr = _this$_messageRegistr.messageElement) === null || _this$_messageRegistr === void 0 || _this$_messageRegistr.remove();
		this._messageRegistry.delete(key);
	}
	_createMessagesContainer() {
		if (this._messagesContainer) return;
		const containerClassName = "cdk-describedby-message-container";
		const serverContainers = this._document.querySelectorAll(`.${containerClassName}[platform="server"]`);
		for (let i = 0; i < serverContainers.length; i++) serverContainers[i].remove();
		const messagesContainer = this._document.createElement("div");
		messagesContainer.style.visibility = "hidden";
		messagesContainer.classList.add(containerClassName);
		messagesContainer.classList.add("cdk-visually-hidden");
		if (!this._platform.isBrowser) messagesContainer.setAttribute("platform", "server");
		this._document.body.appendChild(messagesContainer);
		this._messagesContainer = messagesContainer;
	}
	_removeCdkDescribedByReferenceIds(element) {
		const originalReferenceIds = getAriaReferenceIds(element, "aria-describedby").filter((id) => id.indexOf(CDK_DESCRIBEDBY_ID_PREFIX) != 0);
		element.setAttribute("aria-describedby", originalReferenceIds.join(" "));
	}
	_addMessageReference(element, key) {
		const registeredMessage = this._messageRegistry.get(key);
		addAriaReferencedId(element, "aria-describedby", registeredMessage.messageElement.id);
		element.setAttribute(CDK_DESCRIBEDBY_HOST_ATTRIBUTE, this._id);
		registeredMessage.referenceCount++;
	}
	_removeMessageReference(element, key) {
		const registeredMessage = this._messageRegistry.get(key);
		registeredMessage.referenceCount--;
		removeAriaReferencedId(element, "aria-describedby", registeredMessage.messageElement.id);
		element.removeAttribute(CDK_DESCRIBEDBY_HOST_ATTRIBUTE);
	}
	_isElementDescribedByMessage(element, key) {
		const referenceIds = getAriaReferenceIds(element, "aria-describedby");
		const registeredMessage = this._messageRegistry.get(key);
		const messageId = registeredMessage && registeredMessage.messageElement.id;
		return !!messageId && referenceIds.indexOf(messageId) != -1;
	}
	_canBeDescribed(element, message) {
		if (!this._isElementNode(element)) return false;
		if (message && typeof message === "object") return true;
		const trimmedMessage = message == null ? "" : `${message}`.trim();
		const ariaLabel = element.getAttribute("aria-label");
		return trimmedMessage ? !ariaLabel || ariaLabel.trim() !== trimmedMessage : false;
	}
	_isElementNode(element) {
		return element.nodeType === this._document.ELEMENT_NODE;
	}
};
_AriaDescriber = AriaDescriber;
_defineProperty(AriaDescriber, "ɵfac", function AriaDescriber_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _AriaDescriber)();
});
_defineProperty(AriaDescriber, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _AriaDescriber,
	factory: _AriaDescriber.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(AriaDescriber, [{ type: Service }], () => [], null);
})();
function getKey(message, role) {
	return typeof message === "string" ? `${role || ""}/${message}` : message;
}
function setMessageId(element, serviceId) {
	if (!element.id) element.id = `${CDK_DESCRIBEDBY_ID_PREFIX}-${serviceId}-${nextId++}`;
}
var ConfigurableFocusTrap = class extends FocusTrap {
	get enabled() {
		return this._enabled;
	}
	set enabled(value) {
		this._enabled = value;
		if (this._enabled) this._focusTrapManager.register(this);
		else this._focusTrapManager.deregister(this);
	}
	constructor(_element, _checker, _ngZone, _document, _focusTrapManager, _inertStrategy, config, injector) {
		super(_element, _checker, _ngZone, _document, config.defer, injector);
		_defineProperty(this, "_focusTrapManager", void 0);
		_defineProperty(this, "_inertStrategy", void 0);
		this._focusTrapManager = _focusTrapManager;
		this._inertStrategy = _inertStrategy;
		this._focusTrapManager.register(this);
	}
	destroy() {
		this._focusTrapManager.deregister(this);
		super.destroy();
	}
	_enable() {
		this._inertStrategy.preventFocus(this);
		this.toggleAnchors(true);
	}
	_disable() {
		this._inertStrategy.allowFocus(this);
		this.toggleAnchors(false);
	}
};
var EventListenerFocusTrapInertStrategy = class {
	constructor() {
		_defineProperty(this, "_listener", null);
	}
	preventFocus(focusTrap) {
		if (this._listener) focusTrap._document.removeEventListener("focus", this._listener, true);
		this._listener = (e) => this._trapFocus(focusTrap, e);
		focusTrap._ngZone.runOutsideAngular(() => {
			focusTrap._document.addEventListener("focus", this._listener, true);
		});
	}
	allowFocus(focusTrap) {
		if (!this._listener) return;
		focusTrap._document.removeEventListener("focus", this._listener, true);
		this._listener = null;
	}
	_trapFocus(focusTrap, event) {
		var _target$closest;
		const target = event.target;
		const focusTrapRoot = focusTrap._element;
		if (target && !focusTrapRoot.contains(target) && !((_target$closest = target.closest) === null || _target$closest === void 0 ? void 0 : _target$closest.call(target, "div.cdk-overlay-pane"))) setTimeout(() => {
			if (focusTrap.enabled && !focusTrapRoot.contains(focusTrap._document.activeElement)) focusTrap.focusFirstTabbableElement();
		});
	}
};
var FOCUS_TRAP_INERT_STRATEGY = new InjectionToken("FOCUS_TRAP_INERT_STRATEGY");
var FocusTrapManager = class {
	constructor() {
		_defineProperty(this, "_focusTrapStack", []);
	}
	register(focusTrap) {
		this._focusTrapStack = this._focusTrapStack.filter((ft) => ft !== focusTrap);
		let stack = this._focusTrapStack;
		if (stack.length) stack[stack.length - 1]._disable();
		stack.push(focusTrap);
		focusTrap._enable();
	}
	deregister(focusTrap) {
		focusTrap._disable();
		const stack = this._focusTrapStack;
		const i = stack.indexOf(focusTrap);
		if (i !== -1) {
			stack.splice(i, 1);
			if (stack.length) stack[stack.length - 1]._enable();
		}
	}
};
_FocusTrapManager = FocusTrapManager;
_defineProperty(FocusTrapManager, "ɵfac", function FocusTrapManager_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _FocusTrapManager)();
});
_defineProperty(FocusTrapManager, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _FocusTrapManager,
	factory: _FocusTrapManager.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(FocusTrapManager, [{ type: Service }], null, null);
})();
var ConfigurableFocusTrapFactory = class {
	constructor() {
		_defineProperty(this, "_checker", inject(InteractivityChecker));
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_focusTrapManager", inject(FocusTrapManager));
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_inertStrategy", void 0);
		_defineProperty(this, "_injector", inject(Injector));
		const inertStrategy = inject(FOCUS_TRAP_INERT_STRATEGY, { optional: true });
		this._inertStrategy = inertStrategy || new EventListenerFocusTrapInertStrategy();
	}
	create(element, config = { defer: false }) {
		return new ConfigurableFocusTrap(element, this._checker, this._ngZone, this._document, this._focusTrapManager, this._inertStrategy, config, this._injector);
	}
};
_ConfigurableFocusTrapFactory = ConfigurableFocusTrapFactory;
_defineProperty(ConfigurableFocusTrapFactory, "ɵfac", function ConfigurableFocusTrapFactory_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _ConfigurableFocusTrapFactory)();
});
_defineProperty(ConfigurableFocusTrapFactory, "ɵprov", /*@__PURE__*/ ɵɵdefineService({
	token: _ConfigurableFocusTrapFactory,
	factory: _ConfigurableFocusTrapFactory.ɵfac
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(ConfigurableFocusTrapFactory, [{ type: Service }], () => [], null);
})();
export { LiveAnnouncer as a, normalizePassiveListenerOptions as c, isFakeMousedownFromScreenReader as d, isFakeTouchstartFromScreenReader as f, InteractivityChecker as i, _getEventTarget as l, A11yModule as n, ObserversModule as o, FocusTrapFactory as r, FocusMonitor as s, AriaDescriber as t, _getFocusedElementPierceShadowDom as u };
