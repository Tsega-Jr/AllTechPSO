interface XPayRuntimeConfig {
  merchantBaseUrl?: string;
  merchantPort?: number | string;
}

declare global {
  interface Window {
    __XPAY_CONFIG__?: XPayRuntimeConfig;
  }
}

function resolveMerchantBaseUrl(): string {
  const config = window.__XPAY_CONFIG__ ?? {};
  const configured = config.merchantBaseUrl?.trim();

  if (configured) {
    return configured.replace(/\/+$/, '');
  }

  const port = config.merchantPort ?? 7070;
  return `${window.location.protocol}//${window.location.hostname}:${port}`;
}

export const merchantBaseUrl = resolveMerchantBaseUrl();
export const merchantSignupUrl = `${merchantBaseUrl}/auth/signup`;
export const merchantLoginUrl = `${merchantBaseUrl}/auth/login`;
