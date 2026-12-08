import { t as BidiModule } from "./bidi-CfCTygjK.js";
import { Pl as ɵɵdefineInjector, Wi as setClassMetadata, io as ɵɵdefineNgModule, qn as NgModule } from "./core-DCbbDZWM.js";
import { r as MatRipple } from "./_structural-styles-chunk-8Zgc7FzT.js";
import { n as _defineProperty } from "./objectSpread2-7HcptuV8.js";
// node_modules/@angular/material/fesm2022/_ripple-module-chunk.mjs
var _MatRippleModule;
var MatRippleModule = class {};
_MatRippleModule = MatRippleModule;
_defineProperty(MatRippleModule, "ɵfac", function MatRippleModule_Factory(__ngFactoryType__) {
	return new (__ngFactoryType__ || _MatRippleModule)();
});
_defineProperty(MatRippleModule, "ɵmod", /*@__PURE__*/ ɵɵdefineNgModule({
	type: _MatRippleModule,
	imports: [MatRipple],
	exports: [MatRipple, BidiModule]
}));
_defineProperty(MatRippleModule, "ɵinj", /*@__PURE__*/ ɵɵdefineInjector({ imports: [BidiModule] }));
(() => {
	(typeof ngDevMode === "undefined" || ngDevMode) && setClassMetadata(MatRippleModule, [{
		type: NgModule,
		args: [{
			imports: [MatRipple],
			exports: [MatRipple, BidiModule]
		}]
	}], null, null);
})();
export { MatRippleModule as t };
