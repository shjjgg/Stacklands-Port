// PortMobileProbe.jslib — v1.92: WebGL 侧设备探测(手机浏览器 → 套用手机补丁; 电脑浏览器 → 原版 PC 按键/鼠标)
// 由 Assets/Scripts/Port/PortMobileGate.cs 的 WebGLMobileProbe 通过 DllImport("__Internal") 调用。
mergeInto(LibraryManager.library, {
  PortMobile_IsMobileDevice: function () {
    try {
      var ua = (navigator.userAgent || '').toLowerCase();
      // 1) 明确的手持设备 UA
      if (/(android|iphone|ipad|ipod|mobile|harmonyos|windows phone|blackberry|opera mini)/.test(ua)) return 1;
      // 2) iPadOS 13+ 伪装成 Macintosh
      if (/macintosh/.test(ua) && (navigator.maxTouchPoints || 0) > 1) return 1;
      // 3) 触屏 + 粗指针 + 小屏(触屏平板/折叠屏等)
      var touch = (navigator.maxTouchPoints || 0) > 0 || ('ontouchstart' in window);
      var coarse = false;
      try { coarse = !!(window.matchMedia && window.matchMedia('(pointer: coarse)').matches); } catch (e) {}
      var sw = (window.screen && screen.width) || 0, sh = (window.screen && screen.height) || 0;
      var minSide = Math.min(sw, sh);
      if (coarse && touch && minSide > 0 && minSide <= 1100) return 1;
      return 0;
    } catch (e) { return 0; }
  }
});
