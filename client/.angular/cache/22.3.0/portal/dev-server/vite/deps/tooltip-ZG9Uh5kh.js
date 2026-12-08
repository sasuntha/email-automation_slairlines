import { Qn as Subject, g as takeUntil } from "./esm5-Doa4YBQt.js";
import { t as coerceBooleanProperty } from "./coercion-jtlG8Yt7.js";
import { d as createOverlayRef, f as createRepositionScrollStrategy, h as ComponentPortal, l as createFlexibleConnectedPositionStrategy, o as OverlayModule, v as hasModifierKey } from "./overlay-DMS9jbqh.js";
import { $o as ɵɵloadQuery, Dr as ViewEncapsulation, En as ElementRef, Er as ViewContainerRef, In as Input, Js as ɵɵtextInterpolate, Mc as InjectionToken, Mr as afterNextRender, Nc as Injector, Pl as ɵɵdefineInjector, Qo as ɵɵlistener, S as ViewChild, Sa as ɵɵclassProp, Vc as NgZone, Wi as setClassMetadata, cn as Component, fo as ɵɵdomElementEnd, io as ɵɵdefineNgModule, ir as Renderer2, ml as inject, mo as ɵɵdomListener, no as ɵɵdefineComponent, po as ɵɵdomElementStart, qn as NgModule, qs as ɵɵtext, r as ChangeDetectorRef, ro as ɵɵdefineDirective, ua as ɵɵadvance, uc as ɵɵviewQuery, wn as Directive, xa as ɵɵclassMap, xs as ɵɵqueryRefresh, yc as DOCUMENT } from "./core-DCbbDZWM.js";
import { t as Platform } from "./_platform-chunk-CUlDV5-Q.js";
import { r as coerceNumberProperty } from "./_element-chunk-BvnP0gZt.js";
import "./platform-CPC3w06a.js";
import { n as A11yModule, s as FocusMonitor, t as AriaDescriber } from "./a11y-c9EpSpO0.js";
import { i as Directionality, t as BidiModule } from "./bidi-CfCTygjK.js";
import { a as MediaMatcher, t as _animationsDisabled } from "./_animation-chunk-C3lvXwSN.js";
import { n as _defineProperty, t as _objectSpread2 } from "./objectSpread2-7HcptuV8.js";
import { i as CdkScrollableModule, p as ScrollDispatcher } from "./scrolling-B7AWlvYg.js";
// node_modules/@angular/material/fesm2022/_tooltip-chunk.mjs
var _MatTooltip;
var _TooltipComponent;
var SCROLL_THROTTLE_MS = 20;
function getMatTooltipInvalidPositionError(position) {
	return Error(`Tooltip position "${position}" is invalid.`);
}
var MAT_TOOLTIP_SCROLL_STRATEGY = new InjectionToken("mat-tooltip-scroll-strategy", {
	providedIn: "root",
	factory: () => {
		const injector = inject(Injector);
		return () => createRepositionScrollStrategy(injector, { scrollThrottle: 20 });
	}
});
var MAT_TOOLTIP_DEFAULT_OPTIONS = new InjectionToken("mat-tooltip-default-options", {
	providedIn: "root",
	factory: () => ({
		showDelay: 0,
		hideDelay: 0,
		touchendHideDelay: 1500
	})
});
var TOOLTIP_PANEL_CLASS = "mat-mdc-tooltip-panel";
var PANEL_CLASS = "tooltip-panel";
var passiveListenerOptions = { passive: true };
var MIN_VIEWPORT_TOOLTIP_THRESHOLD = 8;
var UNBOUNDED_ANCHOR_GAP = 8;
var MIN_HEIGHT = 24;
var MAX_WIDTH = 200;
var MatTooltip = class {
	get position() {
		return this._position;
	}
	set position(value) {
		if (value !== this._position) {
			this._position = value;
			if (this._overlayRef) {
				var _this$_tooltipInstanc;
				this._updatePosition(this._overlayRef);
				(_this$_tooltipInstanc = this._tooltipInstance) === null || _this$_tooltipInstanc === void 0 || _this$_tooltipInstanc.show(0);
				this._overlayRef.updatePosition();
			}
		}
	}
	get positionAtOrigin() {
		return this._positionAtOrigin;
	}
	set positionAtOrigin(value) {
		this._positionAtOrigin = coerceBooleanProperty(value);
		this._detach();
		this._overlayRef = null;
	}
	get disabled() {
		return this._disabled;
	}
	set disabled(value) {
		const isDisabled = coerceBooleanProperty(value);
		if (this._disabled !== isDisabled) {
			this._disabled = isDisabled;
			if (isDisabled) this.hide(0);
			else this._setupPointerEnterEventsIfNeeded();
			this._syncAriaDescription(this.message);
		}
	}
	get showDelay() {
		return this._showDelay;
	}
	set showDelay(value) {
		this._showDelay = coerceNumberProperty(value);
	}
	get hideDelay() {
		return this._hideDelay;
	}
	set hideDelay(value) {
		this._hideDelay = coerceNumberProperty(value);
		if (this._tooltipInstance) this._tooltipInstance._mouseLeaveHideDelay = this._hideDelay;
	}
	get message() {
		return this._message;
	}
	set message(value) {
		const oldMessage = this._message;
		this._message = value != null ? String(value).trim() : "";
		if (!this._message && this._isTooltipVisible()) this.hide(0);
		else {
			this._setupPointerEnterEventsIfNeeded();
			this._updateTooltipMessage();
		}
		this._syncAriaDescription(oldMessage);
	}
	get tooltipClass() {
		return this._tooltipClass;
	}
	set tooltipClass(value) {
		this._tooltipClass = value;
		if (this._tooltipInstance) this._setTooltipClass(this._tooltipClass);
	}
	constructor() {
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "_ngZone", inject(NgZone));
		_defineProperty(this, "_platform", inject(Platform));
		_defineProperty(this, "_ariaDescriber", inject(AriaDescriber));
		_defineProperty(this, "_focusMonitor", inject(FocusMonitor));
		_defineProperty(this, "_dir", inject(Directionality));
		_defineProperty(this, "_injector", inject(Injector));
		_defineProperty(this, "_viewContainerRef", inject(ViewContainerRef));
		_defineProperty(this, "_mediaMatcher", inject(MediaMatcher));
		_defineProperty(this, "_document", inject(DOCUMENT));
		_defineProperty(this, "_renderer", inject(Renderer2));
		_defineProperty(this, "_animationsDisabled", _animationsDisabled());
		_defineProperty(this, "_defaultOptions", inject(MAT_TOOLTIP_DEFAULT_OPTIONS, { optional: true }));
		_defineProperty(this, "_overlayRef", null);
		_defineProperty(this, "_tooltipInstance", null);
		_defineProperty(this, "_overlayPanelClass", void 0);
		_defineProperty(this, "_portal", void 0);
		_defineProperty(this, "_position", "below");
		_defineProperty(this, "_positionAtOrigin", false);
		_defineProperty(this, "_disabled", false);
		_defineProperty(this, "_tooltipClass", void 0);
		_defineProperty(this, "_viewInitialized", false);
		_defineProperty(this, "_pointerExitEventsInitialized", false);
		_defineProperty(this, "_tooltipComponent", TooltipComponent);
		_defineProperty(this, "_viewportMargin", 8);
		_defineProperty(this, "_currentPosition", void 0);
		_defineProperty(this, "_cssClassPrefix", "mat-mdc");
		_defineProperty(this, "_ariaDescriptionPending", false);
		_defineProperty(this, "_dirSubscribed", false);
		_defineProperty(this, "_showDelay", void 0);
		_defineProperty(this, "_hideDelay", void 0);
		_defineProperty(this, "touchGestures", "auto");
		_defineProperty(this, "_message", "");
		_defineProperty(this, "_eventCleanups", []);
		_defineProperty(this, "_touchstartTimeout", null);
		_defineProperty(this, "_destroyed", new Subject());
		_defineProperty(this, "_isDestroyed", false);
		_defineProperty(this, "_overlayEventPredicate", (event) => {
			if (event.type === "keydown") return this._isTooltipVisible() && event.keyCode === 27 && !hasModifierKey(event);
			return true;
		});
		const defaultOptions = this._defaultOptions;
		if (defaultOptions) {
			this._showDelay = defaultOptions.showDelay;
			this._hideDelay = defaultOptions.hideDelay;
			if (defaultOptions.position) this.position = defaultOptions.position;
			if (defaultOptions.positionAtOrigin) this.positionAtOrigin = defaultOptions.positionAtOrigin;
			if (defaultOptions.touchGestures) this.touchGestures = defaultOptions.touchGestures;
			if (defaultOptions.tooltipClass) this.tooltipClass = defaultOptions.tooltipClass;
		}
		this._viewportMargin = MIN_VIEWPORT_TOOLTIP_THRESHOLD;
	}
	ngAfterViewInit() {
		this._viewInitialized = true;
		this._setupPointerEnterEventsIfNeeded();
		this._focusMonitor.monitor(this._elementRef).pipe(takeUntil(this._destroyed)).subscribe((origin) => {
			if (!origin) this._ngZone.run(() => this.hide(0));
			else if (origin === "keyboard") this._ngZone.run(() => this.show());
		});
	}
	ngOnDestroy() {
		const nativeElement = this._elementRef.nativeElement;
		if (this._touchstartTimeout) clearTimeout(this._touchstartTimeout);
		if (this._overlayRef) {
			this._overlayRef.dispose();
			this._tooltipInstance = null;
		}
		this._eventCleanups.forEach((cleanup) => cleanup());
		this._eventCleanups.length = 0;
		this._destroyed.next();
		this._destroyed.complete();
		this._isDestroyed = true;
		this._ariaDescriber.removeDescription(nativeElement, this.message, "tooltip");
		this._focusMonitor.stopMonitoring(nativeElement);
	}
	show(delay = this.showDelay, origin) {
		if (this.disabled || !this.message || this._isTooltipVisible()) {
			var _this$_tooltipInstanc2;
			(_this$_tooltipInstanc2 = this._tooltipInstance) === null || _this$_tooltipInstanc2 === void 0 || _this$_tooltipInstanc2._cancelPendingAnimations();
			return;
		}
		const overlayRef = this._createOverlay(origin);
		this._detach();
		this._portal = this._portal || new ComponentPortal(this._tooltipComponent, this._viewContainerRef);
		const instance = this._tooltipInstance = overlayRef.attach(this._portal).instance;
		instance._triggerElement = this._elementRef.nativeElement;
		instance._mouseLeaveHideDelay = this._hideDelay;
		instance.afterHidden().pipe(takeUntil(this._destroyed)).subscribe(() => this._detach());
		this._setTooltipClass(this._tooltipClass);
		this._updateTooltipMessage();
		instance.show(delay);
	}
	hide(delay = this.hideDelay) {
		const instance = this._tooltipInstance;
		if (instance) {
			if (instance.isVisible()) instance.hide(delay);
			else {
				instance._cancelPendingAnimations();
				this._detach();
			}
		}
	}
	toggle(origin) {
		this._isTooltipVisible() ? this.hide() : this.show(void 0, origin);
	}
	_isTooltipVisible() {
		return !!this._tooltipInstance && this._tooltipInstance.isVisible();
	}
	_createOverlay(origin) {
		var _this$_defaultOptions;
		if (this._overlayRef) {
			const existingStrategy = this._overlayRef.getConfig().positionStrategy;
			if ((!this.positionAtOrigin || !origin) && existingStrategy._origin instanceof ElementRef) return this._overlayRef;
			this._detach();
		}
		const scrollableAncestors = this._injector.get(ScrollDispatcher).getAncestorScrollContainers(this._elementRef);
		const panelClass = `${this._cssClassPrefix}-${PANEL_CLASS}`;
		const strategy = createFlexibleConnectedPositionStrategy(this._injector, this.positionAtOrigin ? origin || this._elementRef : this._elementRef).withTransformOriginOn(`.${this._cssClassPrefix}-tooltip`).withFlexibleDimensions(false).withViewportMargin(this._viewportMargin).withScrollableContainers(scrollableAncestors).withPopoverLocation("global");
		strategy.positionChanges.pipe(takeUntil(this._destroyed)).subscribe((change) => {
			this._updateCurrentPositionClass(change.connectionPair);
			if (this._tooltipInstance) {
				if (change.scrollableViewProperties.isOverlayClipped && this._tooltipInstance.isVisible()) this._ngZone.run(() => this.hide(0));
			}
		});
		this._overlayRef = createOverlayRef(this._injector, {
			direction: this._dir,
			positionStrategy: strategy,
			panelClass: this._overlayPanelClass ? [...this._overlayPanelClass, panelClass] : panelClass,
			scrollStrategy: this._injector.get(MAT_TOOLTIP_SCROLL_STRATEGY)(),
			disableAnimations: this._animationsDisabled,
			eventPredicate: this._overlayEventPredicate
		});
		this._updatePosition(this._overlayRef);
		this._overlayRef.detachments().pipe(takeUntil(this._destroyed)).subscribe(() => this._detach());
		this._overlayRef.outsidePointerEvents().pipe(takeUntil(this._destroyed)).subscribe(() => {
			var _this$_tooltipInstanc3;
			return (_this$_tooltipInstanc3 = this._tooltipInstance) === null || _this$_tooltipInstanc3 === void 0 ? void 0 : _this$_tooltipInstanc3._handleBodyInteraction();
		});
		this._overlayRef.keydownEvents().pipe(takeUntil(this._destroyed)).subscribe((event) => {
			event.preventDefault();
			event.stopPropagation();
			this._ngZone.run(() => this.hide(0));
		});
		if ((_this$_defaultOptions = this._defaultOptions) === null || _this$_defaultOptions === void 0 ? void 0 : _this$_defaultOptions.disableTooltipInteractivity) this._overlayRef.addPanelClass(`${this._cssClassPrefix}-tooltip-panel-non-interactive`);
		if (!this._dirSubscribed) {
			this._dirSubscribed = true;
			this._dir.change.pipe(takeUntil(this._destroyed)).subscribe(() => {
				if (this._overlayRef) this._updatePosition(this._overlayRef);
			});
		}
		return this._overlayRef;
	}
	_detach() {
		if (this._overlayRef && this._overlayRef.hasAttached()) this._overlayRef.detach();
		this._tooltipInstance = null;
	}
	_updatePosition(overlayRef) {
		const position = overlayRef.getConfig().positionStrategy;
		const origin = this._getOrigin();
		const overlay = this._getOverlayPosition();
		position.withPositions([this._addOffset(_objectSpread2(_objectSpread2({}, origin.main), overlay.main)), this._addOffset(_objectSpread2(_objectSpread2({}, origin.fallback), overlay.fallback))]);
	}
	_addOffset(position) {
		const offset = UNBOUNDED_ANCHOR_GAP;
		const isLtr = !this._dir || this._dir.value == "ltr";
		if (position.originY === "top") position.offsetY = -8;
		else if (position.originY === "bottom") position.offsetY = offset;
		else if (position.originX === "start") position.offsetX = isLtr ? -8 : offset;
		else if (position.originX === "end") position.offsetX = isLtr ? offset : -8;
		return position;
	}
	_getOrigin() {
		const isLtr = !this._dir || this._dir.value == "ltr";
		const position = this.position;
		let originPosition;
		if (position == "above" || position == "below") originPosition = {
			originX: "center",
			originY: position == "above" ? "top" : "bottom"
		};
		else if (position == "before" || position == "left" && isLtr || position == "right" && !isLtr) originPosition = {
			originX: "start",
			originY: "center"
		};
		else if (position == "after" || position == "right" && isLtr || position == "left" && !isLtr) originPosition = {
			originX: "end",
			originY: "center"
		};
		else if (typeof ngDevMode === "undefined" || ngDevMode) throw getMatTooltipInvalidPositionError(position);
		const { x, y } = this._invertPosition(originPosition.originX, originPosition.originY);
		return {
			main: originPosition,
			fallback: {
				originX: x,
				originY: y
			}
		};
	}
	_getOverlayPosition() {
		const isLtr = !this._dir || this._dir.value == "ltr";
		const position = this.position;
		let overlayPosition;
		if (position == "above") overlayPosition = {
			overlayX: "center",
			overlayY: "bottom"
		};
		else if (position == "below") overlayPosition = {
			overlayX: "center",
			overlayY: "top"
		};
		else if (position == "before" || position == "left" && isLtr || position == "right" && !isLtr) overlayPosition = {
			overlayX: "end",
			overlayY: "center"
		};
		else if (position == "after" || position == "right" && isLtr || position == "left" && !isLtr) overlayPosition = {
			overlayX: "start",
			overlayY: "center"
		};
		else if (typeof ngDevMode === "undefined" || ngDevMode) throw getMatTooltipInvalidPositionError(position);
		const { x, y } = this._invertPosition(overlayPosition.overlayX, overlayPosition.overlayY);
		return {
			main: overlayPosition,
			fallback: {
				overlayX: x,
				overlayY: y
			}
		};
	}
	_updateTooltipMessage() {
		if (this._tooltipInstance) {
			this._tooltipInstance.message = this.message;
			this._tooltipInstance._markForCheck();
			afterNextRender(() => {
				if (this._tooltipInstance) this._overlayRef.updatePosition();
			}, { injector: this._injector });
		}
	}
	_setTooltipClass(tooltipClass) {
		if (this._tooltipInstance) {
			this._tooltipInstance.tooltipClass = tooltipClass instanceof Set ? Array.from(tooltipClass) : tooltipClass;
			this._tooltipInstance._markForCheck();
		}
	}
	_invertPosition(x, y) {
		if (this.position === "above" || this.position === "below") {
			if (y === "top") y = "bottom";
			else if (y === "bottom") y = "top";
		} else if (x === "end") x = "start";
		else if (x === "start") x = "end";
		return {
			x,
			y
		};
	}
	_updateCurrentPositionClass(connectionPair) {
		const { overlayY, originX, originY } = connectionPair;
		let newPosition;
		if (overlayY === "center") {
			if (this._dir && this._dir.value === "rtl") newPosition = originX === "end" ? "left" : "right";
			else newPosition = originX === "start" ? "left" : "right";
		} else newPosition = overlayY === "bottom" && originY === "top" ? "above" : "below";
		if (newPosition !== this._currentPosition) {
			const overlayRef = this._overlayRef;
			if (overlayRef) {
				const classPrefix = `${this._cssClassPrefix}-${PANEL_CLASS}-`;
				overlayRef.removePanelClass(classPrefix + this._currentPosition);
				overlayRef.addPanelClass(classPrefix + newPosition);
			}
			this._currentPosition = newPosition;
		}
	}
	_setupPointerEnterEventsIfNeeded() {
		if (this._disabled || !this.message || !this._viewInitialized || this._eventCleanups.length) return;
		if (!this._isTouchPlatform()) this._addListener("mouseenter", (event) => {
			this._setupPointerExitEventsIfNeeded();
			let point = void 0;
			if (event.x !== void 0 && event.y !== void 0) point = event;
			this.show(void 0, point);
		});
		else if (this.touchGestures !== "off") {
			this._disableNativeGesturesIfNecessary();
			this._addListener("touchstart", (event) => {
				var _event$targetTouches, _this$_defaultOptions2, _this$_defaultOptions3;
				const touch = (_event$targetTouches = event.targetTouches) === null || _event$targetTouches === void 0 ? void 0 : _event$targetTouches[0];
				const origin = touch ? {
					x: touch.clientX,
					y: touch.clientY
				} : void 0;
				this._setupPointerExitEventsIfNeeded();
				if (this._touchstartTimeout) clearTimeout(this._touchstartTimeout);
				const DEFAULT_LONGPRESS_DELAY = 500;
				this._touchstartTimeout = setTimeout(() => {
					this._touchstartTimeout = null;
					this.show(void 0, origin);
				}, (_this$_defaultOptions2 = (_this$_defaultOptions3 = this._defaultOptions) === null || _this$_defaultOptions3 === void 0 ? void 0 : _this$_defaultOptions3.touchLongPressShowDelay) !== null && _this$_defaultOptions2 !== void 0 ? _this$_defaultOptions2 : DEFAULT_LONGPRESS_DELAY);
			});
		}
	}
	_setupPointerExitEventsIfNeeded() {
		if (this._pointerExitEventsInitialized) return;
		this._pointerExitEventsInitialized = true;
		if (!this._isTouchPlatform()) {
			this._addListener("mouseleave", (event) => {
				var _this$_overlayRef;
				const newTarget = event.relatedTarget;
				if (!newTarget || !((_this$_overlayRef = this._overlayRef) === null || _this$_overlayRef === void 0 ? void 0 : _this$_overlayRef.overlayElement.contains(newTarget))) this.hide();
			});
			this._addListener("wheel", (event) => {
				if (this._isTooltipVisible()) {
					const elementUnderPointer = this._document.elementFromPoint(event.clientX, event.clientY);
					const element = this._elementRef.nativeElement;
					if (elementUnderPointer !== element && !element.contains(elementUnderPointer)) this.hide();
				}
			});
		} else if (this.touchGestures !== "off") {
			this._disableNativeGesturesIfNecessary();
			const touchendListener = () => {
				var _this$_defaultOptions4;
				if (this._touchstartTimeout) clearTimeout(this._touchstartTimeout);
				this.hide((_this$_defaultOptions4 = this._defaultOptions) === null || _this$_defaultOptions4 === void 0 ? void 0 : _this$_defaultOptions4.touchendHideDelay);
			};
			this._addListener("touchend", touchendListener);
			this._addListener("touchcancel", touchendListener);
		}
	}
	_addListener(name, listener) {
		this._eventCleanups.push(this._renderer.listen(this._elementRef.nativeElement, name, listener, passiveListenerOptions));
	}
	_isTouchPlatform() {
		var _this$_defaultOptions5;
		const detectHoverCapability = (_this$_defaultOptions5 = this._defaultOptions) === null || _this$_defaultOptions5 === void 0 ? void 0 : _this$_defaultOptions5.detectHoverCapability;
		if (typeof detectHoverCapability === "function") return !detectHoverCapability();
		if (this._platform.IOS || this._platform.ANDROID) return true;
		else if (!this._platform.isBrowser) return false;
		return !!detectHoverCapability && this._mediaMatcher.matchMedia("(any-hover: none)").matches;
	}
	_disableNativeGesturesIfNecessary() {
		const gestures = this.touchGestures;
		if (gestures !== "off") {
			const element = this._elementRef.nativeElement;
			const style = element.style;
			if (gestures === "on" || element.nodeName !== "INPUT" && element.nodeName !== "TEXTAREA") style["userSelect"] = style["msUserSelect"] = style["webkitUserSelect"] = style["MozUserSelect"] = "none";
			if (gestures === "on" || !element.draggable) style["webkitUserDrag"] = "none";
			style["touchAction"] = "none";
			style["webkitTapHighlightColor"] = "transparent";
		}
	}
	_syncAriaDescription(oldMessage) {
		if (this._ariaDescriptionPending) return;
		this._ariaDescriptionPending = true;
		this._ariaDescriber.removeDescription(this._elementRef.nativeElement, oldMessage, "tooltip");
		if (!this._isDestroyed) afterNextRender({ write: () => {
			this._ariaDescriptionPending = false;
			if (this.message && !this.disabled) this._ariaDescriber.describe(this._elementRef.nativeElement, this.message, "tooltip");
		} }, { injector: this._injector });
	}
};
_MatTooltip = MatTooltip;
_defineProperty(MatTooltip, "ɵfac", function MatTooltip_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _MatTooltip)();
});
_defineProperty(MatTooltip, "ɵdir", /*@__PURE__*/ ɵɵdefineDirective({
	type: _MatTooltip,
	selectors: [[
		"",
		"matTooltip",
		""
	]],
	hostAttrs: [1, "mat-mdc-tooltip-trigger"],
	hostVars: 2,
	hostBindings: function MatTooltip_HostBindings(rf, ctx) {
		if (rf & 2) ɵɵclassProp("mat-mdc-tooltip-disabled", ctx.disabled);
	},
	inputs: {
		position: [
			0,
			"matTooltipPosition",
			"position"
		],
		positionAtOrigin: [
			0,
			"matTooltipPositionAtOrigin",
			"positionAtOrigin"
		],
		disabled: [
			0,
			"matTooltipDisabled",
			"disabled"
		],
		showDelay: [
			0,
			"matTooltipShowDelay",
			"showDelay"
		],
		hideDelay: [
			0,
			"matTooltipHideDelay",
			"hideDelay"
		],
		touchGestures: [
			0,
			"matTooltipTouchGestures",
			"touchGestures"
		],
		message: [
			0,
			"matTooltip",
			"message"
		],
		tooltipClass: [
			0,
			"matTooltipClass",
			"tooltipClass"
		]
	},
	exportAs: ["matTooltip"]
}));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(MatTooltip, [{
		type: Directive,
		args: [{
			selector: "[matTooltip]",
			exportAs: "matTooltip",
			host: {
				"class": "mat-mdc-tooltip-trigger",
				"[class.mat-mdc-tooltip-disabled]": "disabled"
			}
		}]
	}], () => [], {
		position: [{
			type: Input,
			args: ["matTooltipPosition"]
		}],
		positionAtOrigin: [{
			type: Input,
			args: ["matTooltipPositionAtOrigin"]
		}],
		disabled: [{
			type: Input,
			args: ["matTooltipDisabled"]
		}],
		showDelay: [{
			type: Input,
			args: ["matTooltipShowDelay"]
		}],
		hideDelay: [{
			type: Input,
			args: ["matTooltipHideDelay"]
		}],
		touchGestures: [{
			type: Input,
			args: ["matTooltipTouchGestures"]
		}],
		message: [{
			type: Input,
			args: ["matTooltip"]
		}],
		tooltipClass: [{
			type: Input,
			args: ["matTooltipClass"]
		}]
	});
})();
var TooltipComponent = class {
	constructor() {
		_defineProperty(this, "_changeDetectorRef", inject(ChangeDetectorRef));
		_defineProperty(this, "_elementRef", inject(ElementRef));
		_defineProperty(this, "_isMultiline", false);
		_defineProperty(this, "message", void 0);
		_defineProperty(this, "tooltipClass", void 0);
		_defineProperty(this, "_showTimeoutId", void 0);
		_defineProperty(this, "_hideTimeoutId", void 0);
		_defineProperty(this, "_triggerElement", void 0);
		_defineProperty(this, "_mouseLeaveHideDelay", void 0);
		_defineProperty(this, "_animationsDisabled", _animationsDisabled());
		_defineProperty(this, "_tooltip", void 0);
		_defineProperty(this, "_closeOnInteraction", false);
		_defineProperty(this, "_isVisible", false);
		_defineProperty(this, "_onHide", new Subject());
		_defineProperty(this, "_showAnimation", "mat-mdc-tooltip-show");
		_defineProperty(this, "_hideAnimation", "mat-mdc-tooltip-hide");
	}
	show(delay) {
		if (this._hideTimeoutId != null) clearTimeout(this._hideTimeoutId);
		this._showTimeoutId = setTimeout(() => {
			this._toggleVisibility(true);
			this._showTimeoutId = void 0;
		}, delay);
	}
	hide(delay) {
		if (this._showTimeoutId != null) clearTimeout(this._showTimeoutId);
		this._hideTimeoutId = setTimeout(() => {
			this._toggleVisibility(false);
			this._hideTimeoutId = void 0;
		}, delay);
	}
	afterHidden() {
		return this._onHide;
	}
	isVisible() {
		return this._isVisible;
	}
	ngOnDestroy() {
		this._cancelPendingAnimations();
		this._onHide.complete();
		this._triggerElement = null;
	}
	_handleBodyInteraction() {
		if (this._closeOnInteraction) this.hide(0);
	}
	_markForCheck() {
		this._changeDetectorRef.markForCheck();
	}
	_handleMouseLeave({ relatedTarget }) {
		if (!relatedTarget || !this._triggerElement.contains(relatedTarget)) {
			if (this.isVisible()) this.hide(this._mouseLeaveHideDelay);
			else this._finalizeAnimation(false);
		}
	}
	_onShow() {
		this._isMultiline = this._isTooltipMultiline();
		this._markForCheck();
	}
	_isTooltipMultiline() {
		const rect = this._elementRef.nativeElement.getBoundingClientRect();
		return rect.height > MIN_HEIGHT && rect.width >= MAX_WIDTH;
	}
	_handleAnimationEnd({ animationName }) {
		if (animationName === this._showAnimation || animationName === this._hideAnimation) this._finalizeAnimation(animationName === this._showAnimation);
	}
	_cancelPendingAnimations() {
		if (this._showTimeoutId != null) clearTimeout(this._showTimeoutId);
		if (this._hideTimeoutId != null) clearTimeout(this._hideTimeoutId);
		this._showTimeoutId = this._hideTimeoutId = void 0;
	}
	_finalizeAnimation(toVisible) {
		if (toVisible) this._closeOnInteraction = true;
		else if (!this.isVisible()) this._onHide.next();
	}
	_toggleVisibility(isVisible) {
		const tooltip = this._tooltip.nativeElement;
		const showClass = this._showAnimation;
		const hideClass = this._hideAnimation;
		tooltip.classList.remove(isVisible ? hideClass : showClass);
		tooltip.classList.add(isVisible ? showClass : hideClass);
		if (this._isVisible !== isVisible) {
			this._isVisible = isVisible;
			this._changeDetectorRef.markForCheck();
		}
		if (isVisible && !this._animationsDisabled && typeof getComputedStyle === "function") {
			const styles = getComputedStyle(tooltip);
			if (styles.getPropertyValue("animation-duration") === "0s" || styles.getPropertyValue("animation-name") === "none") this._animationsDisabled = true;
		}
		if (isVisible) this._onShow();
		if (this._animationsDisabled) {
			tooltip.classList.add("_mat-animation-noopable");
			this._finalizeAnimation(isVisible);
		}
	}
};
_TooltipComponent = TooltipComponent;
_defineProperty(TooltipComponent, "ɵfac", function TooltipComponent_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _TooltipComponent)();
});
_defineProperty(TooltipComponent, "ɵcmp", (function() {
	const _c0 = ["tooltip"];
	return /*@__PURE__*/ ɵɵdefineComponent({
		type: _TooltipComponent,
		selectors: [["mat-tooltip-component"]],
		viewQuery: function TooltipComponent_Query(rf, ctx) {
			if (rf & 1) ɵɵviewQuery(_c0, 7);
			if (rf & 2) {
				let _t = void 0;
				ɵɵqueryRefresh(_t = ɵɵloadQuery()) && (ctx._tooltip = _t.first);
			}
		},
		hostAttrs: ["aria-hidden", "true"],
		hostBindings: function TooltipComponent_HostBindings(rf, ctx) {
			if (rf & 1) ɵɵlistener("mouseleave", function TooltipComponent_mouseleave_HostBindingHandler($event) {
				return ctx._handleMouseLeave($event);
			});
		},
		decls: 4,
		vars: 5,
		consts: [
			["tooltip", ""],
			[
				1,
				"mdc-tooltip",
				"mat-mdc-tooltip",
				3,
				"animationend"
			],
			[
				1,
				"mat-mdc-tooltip-surface",
				"mdc-tooltip__surface"
			]
		],
		template: function TooltipComponent_Template(rf, ctx) {
			if (rf & 1) {
				ɵɵdomElementStart(0, "div", 1, 0);
				ɵɵdomListener("animationend", function TooltipComponent_Template_div_animationend_0_listener($event) {
					return ctx._handleAnimationEnd($event);
				});
				ɵɵdomElementStart(2, "div", 2);
				ɵɵtext(3);
				ɵɵdomElementEnd()();
			}
			if (rf & 2) {
				ɵɵclassMap(ctx.tooltipClass);
				ɵɵclassProp("mdc-tooltip--multiline", ctx._isMultiline);
				ɵɵadvance(3);
				ɵɵtextInterpolate(ctx.message);
			}
		},
		styles: [".mat-mdc-tooltip {\n  position: relative;\n  transform: scale(0);\n  display: inline-flex;\n}\n.mat-mdc-tooltip::before {\n  content: \"\";\n  top: 0;\n  right: 0;\n  bottom: 0;\n  left: 0;\n  z-index: -1;\n  position: absolute;\n}\n.mat-mdc-tooltip-panel-below .mat-mdc-tooltip::before {\n  top: -8px;\n}\n.mat-mdc-tooltip-panel-above .mat-mdc-tooltip::before {\n  bottom: -8px;\n}\n.mat-mdc-tooltip-panel-right .mat-mdc-tooltip::before {\n  left: -8px;\n}\n.mat-mdc-tooltip-panel-left .mat-mdc-tooltip::before {\n  right: -8px;\n}\n.mat-mdc-tooltip._mat-animation-noopable {\n  animation: none;\n  transform: scale(1);\n}\n\n.mat-mdc-tooltip-surface {\n  word-break: normal;\n  overflow-wrap: anywhere;\n  padding: 4px 8px;\n  min-width: 40px;\n  max-width: 200px;\n  min-height: 24px;\n  max-height: 40vh;\n  box-sizing: border-box;\n  overflow: hidden;\n  text-align: center;\n  will-change: transform, opacity;\n  background-color: var(--%NS%mat-tooltip-container-color, var(--%NS%mat-sys-inverse-surface));\n  color: var(--%NS%mat-tooltip-supporting-text-color, var(--%NS%mat-sys-inverse-on-surface));\n  border-radius: var(--%NS%mat-tooltip-container-shape, var(--%NS%mat-sys-corner-extra-small));\n  font-family: var(--%NS%mat-tooltip-supporting-text-font, var(--%NS%mat-sys-body-small-font));\n  font-size: var(--%NS%mat-tooltip-supporting-text-size, var(--%NS%mat-sys-body-small-size));\n  font-weight: var(--%NS%mat-tooltip-supporting-text-weight, var(--%NS%mat-sys-body-small-weight));\n  line-height: var(--%NS%mat-tooltip-supporting-text-line-height, var(--%NS%mat-sys-body-small-line-height));\n  letter-spacing: var(--%NS%mat-tooltip-supporting-text-tracking, var(--%NS%mat-sys-body-small-tracking));\n}\n.mat-mdc-tooltip-surface::before {\n  position: absolute;\n  box-sizing: border-box;\n  width: 100%;\n  height: 100%;\n  top: 0;\n  left: 0;\n  border: 1px solid transparent;\n  border-radius: inherit;\n  content: \"\";\n  pointer-events: none;\n}\n.mdc-tooltip--multiline .mat-mdc-tooltip-surface {\n  text-align: left;\n}\n[dir=rtl] .mdc-tooltip--multiline .mat-mdc-tooltip-surface {\n  text-align: right;\n}\n\n.mat-mdc-tooltip-panel {\n  line-height: normal;\n}\n.mat-mdc-tooltip-panel.mat-mdc-tooltip-panel-non-interactive {\n  pointer-events: none;\n}\n\n@keyframes mat-mdc-tooltip-show {\n  0% {\n    opacity: 0;\n    transform: scale(0.8);\n  }\n  100% {\n    opacity: 1;\n    transform: scale(1);\n  }\n}\n@keyframes mat-mdc-tooltip-hide {\n  0% {\n    opacity: 1;\n    transform: scale(1);\n  }\n  100% {\n    opacity: 0;\n    transform: scale(0.8);\n  }\n}\n.mat-mdc-tooltip-show {\n  animation: mat-mdc-tooltip-show 150ms cubic-bezier(0, 0, 0.2, 1) forwards;\n}\n\n.mat-mdc-tooltip-hide {\n  animation: mat-mdc-tooltip-hide 75ms cubic-bezier(0.4, 0, 1, 1) forwards;\n}\n"],
		encapsulation: 2
	});
})());
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(TooltipComponent, [{
		type: Component,
		args: [{
			selector: "mat-tooltip-component",
			encapsulation: ViewEncapsulation.None,
			host: {
				"(mouseleave)": "_handleMouseLeave($event)",
				"aria-hidden": "true"
			},
			template: "<div\n  #tooltip\n  class=\"mdc-tooltip mat-mdc-tooltip\"\n  [class]=\"tooltipClass\"\n  (animationend)=\"_handleAnimationEnd($event)\"\n  [class.mdc-tooltip--multiline]=\"_isMultiline\">\n  <div class=\"mat-mdc-tooltip-surface mdc-tooltip__surface\">{{message}}</div>\n</div>\n",
			styles: [".mat-mdc-tooltip {\n  position: relative;\n  transform: scale(0);\n  display: inline-flex;\n}\n.mat-mdc-tooltip::before {\n  content: \"\";\n  top: 0;\n  right: 0;\n  bottom: 0;\n  left: 0;\n  z-index: -1;\n  position: absolute;\n}\n.mat-mdc-tooltip-panel-below .mat-mdc-tooltip::before {\n  top: -8px;\n}\n.mat-mdc-tooltip-panel-above .mat-mdc-tooltip::before {\n  bottom: -8px;\n}\n.mat-mdc-tooltip-panel-right .mat-mdc-tooltip::before {\n  left: -8px;\n}\n.mat-mdc-tooltip-panel-left .mat-mdc-tooltip::before {\n  right: -8px;\n}\n.mat-mdc-tooltip._mat-animation-noopable {\n  animation: none;\n  transform: scale(1);\n}\n\n.mat-mdc-tooltip-surface {\n  word-break: normal;\n  overflow-wrap: anywhere;\n  padding: 4px 8px;\n  min-width: 40px;\n  max-width: 200px;\n  min-height: 24px;\n  max-height: 40vh;\n  box-sizing: border-box;\n  overflow: hidden;\n  text-align: center;\n  will-change: transform, opacity;\n  background-color: var(--mat-tooltip-container-color, var(--mat-sys-inverse-surface));\n  color: var(--mat-tooltip-supporting-text-color, var(--mat-sys-inverse-on-surface));\n  border-radius: var(--mat-tooltip-container-shape, var(--mat-sys-corner-extra-small));\n  font-family: var(--mat-tooltip-supporting-text-font, var(--mat-sys-body-small-font));\n  font-size: var(--mat-tooltip-supporting-text-size, var(--mat-sys-body-small-size));\n  font-weight: var(--mat-tooltip-supporting-text-weight, var(--mat-sys-body-small-weight));\n  line-height: var(--mat-tooltip-supporting-text-line-height, var(--mat-sys-body-small-line-height));\n  letter-spacing: var(--mat-tooltip-supporting-text-tracking, var(--mat-sys-body-small-tracking));\n}\n.mat-mdc-tooltip-surface::before {\n  position: absolute;\n  box-sizing: border-box;\n  width: 100%;\n  height: 100%;\n  top: 0;\n  left: 0;\n  border: 1px solid transparent;\n  border-radius: inherit;\n  content: \"\";\n  pointer-events: none;\n}\n.mdc-tooltip--multiline .mat-mdc-tooltip-surface {\n  text-align: left;\n}\n[dir=rtl] .mdc-tooltip--multiline .mat-mdc-tooltip-surface {\n  text-align: right;\n}\n\n.mat-mdc-tooltip-panel {\n  line-height: normal;\n}\n.mat-mdc-tooltip-panel.mat-mdc-tooltip-panel-non-interactive {\n  pointer-events: none;\n}\n\n@keyframes mat-mdc-tooltip-show {\n  0% {\n    opacity: 0;\n    transform: scale(0.8);\n  }\n  100% {\n    opacity: 1;\n    transform: scale(1);\n  }\n}\n@keyframes mat-mdc-tooltip-hide {\n  0% {\n    opacity: 1;\n    transform: scale(1);\n  }\n  100% {\n    opacity: 0;\n    transform: scale(0.8);\n  }\n}\n.mat-mdc-tooltip-show {\n  animation: mat-mdc-tooltip-show 150ms cubic-bezier(0, 0, 0.2, 1) forwards;\n}\n\n.mat-mdc-tooltip-hide {\n  animation: mat-mdc-tooltip-hide 75ms cubic-bezier(0.4, 0, 1, 1) forwards;\n}\n"]
		}]
	}], null, { _tooltip: [{
		type: ViewChild,
		args: ["tooltip", { static: true }]
	}] });
})();
// node_modules/@angular/material/fesm2022/tooltip.mjs
var _MatTooltipModule;
var MatTooltipModule = class {};
_MatTooltipModule = MatTooltipModule;
_defineProperty(MatTooltipModule, "ɵfac", function MatTooltipModule_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _MatTooltipModule)();
});
_defineProperty(MatTooltipModule, "ɵmod", /*@__PURE__*/ ɵɵdefineNgModule({
	type: _MatTooltipModule,
	imports: [
		A11yModule,
		OverlayModule,
		MatTooltip,
		TooltipComponent
	],
	exports: [
		MatTooltip,
		TooltipComponent,
		BidiModule,
		CdkScrollableModule
	]
}));
_defineProperty(MatTooltipModule, "ɵinj", /*@__PURE__*/ ɵɵdefineInjector({ imports: [
	A11yModule,
	OverlayModule,
	BidiModule,
	CdkScrollableModule
] }));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(MatTooltipModule, [{
		type: NgModule,
		args: [{
			imports: [
				A11yModule,
				OverlayModule,
				MatTooltip,
				TooltipComponent
			],
			exports: [
				MatTooltip,
				TooltipComponent,
				BidiModule,
				CdkScrollableModule
			]
		}]
	}], null, null);
})();
export { SCROLL_THROTTLE_MS as a, getMatTooltipInvalidPositionError as c, MatTooltip as i, MAT_TOOLTIP_DEFAULT_OPTIONS as n, TOOLTIP_PANEL_CLASS as o, MAT_TOOLTIP_SCROLL_STRATEGY as r, TooltipComponent as s, MatTooltipModule as t };
