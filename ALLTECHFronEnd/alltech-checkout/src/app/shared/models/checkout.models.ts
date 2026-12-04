export interface ApiResponse<T> {
  success: boolean;
  data: T;
  error?: {
    code: string;
    message: string;
  };
}

export interface MerchantBranding {
  businessName: string;
  logoUrl?: string;
  primaryColor?: string;
  accentColor?: string;
  supportEmail?: string;
  supportPhone?: string;
  isVerified: boolean;
}

export interface PaymentIntent {
  id: string;
  merchantId: string;
  orderReference: string;
  title: string;
  description?: string;
  amountMinorUnits: number;
  currency: string;
  preferredProvider: string;
  status: number | string;
  returnUrl: string;
  /** CHK-01-T04: return URL with backend-signed params (paymentId, status, ts, sig) — present once the outcome is terminal. */
  signedReturnUrl?: string;
  customerName?: string;
  customerPhone?: string;
  customerEmail?: string;
  merchantName?: string;
  branding?: MerchantBranding;
  createdAtUtc: string;
  expiresAtUtc: string;
  /** True for test-key (sandbox) intents; enables the simulated approval step. */
  isSandbox?: boolean;
}

export interface ProcessPaymentRequest {
  providerCode: string;
  payerPhone?: string;
  payerName?: string;
  payerEmail?: string;
}

export interface ProcessPaymentResult {
  success: boolean;
  redirectUrl?: string;
  attemptReference?: string;
  errorMessage?: string;
}
