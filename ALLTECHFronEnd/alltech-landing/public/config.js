// Runtime configuration. This file is overwritten per environment by deploy.ps1.
// The merchant portal is hosted on its own IIS site/port; the landing page resolves
// its host from window.location and swaps in the merchant port below.
window.__XPAY_CONFIG__ = {
  merchantPort: 7070
};
