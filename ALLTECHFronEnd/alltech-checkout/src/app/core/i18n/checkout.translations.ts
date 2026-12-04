export type SupportedLang = 'en' | 'am';

export interface CheckoutTranslations {
  tabWallet: string;
  tabWalletSub: string;
  tabCard: string;
  tabCardSub: string;
  tabBank: string;
  tabBankSub: string;
  tabQr: string;
  tabQrSub: string;
  orderRef: string;
  description: string;
  totalToPay: string;
  timeLeft: string;
  acceptedMethods: string;
  nameLabel: string;
  namePlaceholder: string;
  nameError: string;
  phoneLabel: string;
  emailLabel: string;
  emailPlaceholder: string;
  emailError: string;
  phoneHintTelebirr: string;
  phoneHintMpesa: string;
  phoneHintCbe: string;
  cardNameLabel: string;
  cardNamePlaceholder: string;
  cardNumberLabel: string;
  cardExpiryLabel: string;
  cardCvvLabel: string;
  bankAccountLabel: string;
  bankAccountPlaceholder: string;
  qrPrompt: string;
  payButton: string;
  processing: string;
  cancelReturn: string;
  securedBy: string;
  sessionExpiredTitle: string;
  sessionExpiredDesc: string;
  reloadPage: string;
  ussdTitle: string;
  ussdPrompt: string;
  cancelWaiting: string;
}

export const TRANSLATIONS: Record<SupportedLang, CheckoutTranslations> = {
  en: {
    tabWallet: 'Mobile Wallets',
    tabWalletSub: 'Telebirr, CBE Birr, M-PESA',
    tabCard: 'Debit & Cards',
    tabCardSub: 'Visa, Mastercard & Local',
    tabBank: 'Bank Transfer',
    tabBankSub: 'Direct Commercial Bank',
    tabQr: 'QR Code Scan',
    tabQrSub: 'Instant camera / app scan',
    orderRef: 'Order Reference',
    description: 'Description',
    totalToPay: 'Total to Pay',
    timeLeft: 'left',
    acceptedMethods: 'Accepted payment methods:',
    nameLabel: 'Payer Full Name',
    namePlaceholder: 'e.g. Abebe Kebede',
    nameError: 'Payer full name is required (at least 2 characters).',
    phoneLabel: 'Payer Mobile Phone Number',
    emailLabel: 'Email Address',
    emailPlaceholder: 'e.g. abebe@example.com (optional)',
    emailError: 'Please enter a valid email address.',
    phoneHintTelebirr: 'Enter Ethio Telecom mobile number starting with 09 or 9.',
    phoneHintMpesa: 'Enter Safaricom mobile number starting with 07 or 7.',
    phoneHintCbe: 'Enter Ethio Telecom (09/9) or Safaricom (07/7) mobile number.',
    cardNameLabel: 'Cardholder Name',
    cardNamePlaceholder: 'e.g. Abebe Bikila',
    cardNumberLabel: 'Card Number',
    cardExpiryLabel: 'Expiry Date',
    cardCvvLabel: 'CVV / CVC',
    bankAccountLabel: 'Bank Account Number',
    bankAccountPlaceholder: '1000 1234 5678 9',
    qrPrompt: 'Click Complete Payment below to generate and display the full-screen dynamic QR code.',
    payButton: 'Complete Payment',
    processing: 'Authorizing Transaction...',
    cancelReturn: 'Cancel and return to merchant',
    securedBy: 'PCI-DSS Compliant • 256-bit SSL Encrypted • Powered by ALL-Tech Payment',
    sessionExpiredTitle: 'Payment Session Expired',
    sessionExpiredDesc: 'This payment session has expired for your security. Please return to the merchant and initiate a new payment.',
    reloadPage: 'Reload Session',
    ussdTitle: 'Approve Payment on Your Mobile',
    ussdPrompt: 'Please check your mobile phone. Enter your PIN on the prompt to confirm payment.',
    cancelWaiting: 'Cancel & Return'
  },
  am: {
    tabWallet: 'የሞባይል ቦርሳዎች',
    tabWalletSub: 'ቴሌብር፣ ሲቢኢ ብር፣ ኤም-ፔሳ',
    tabCard: 'ካርድ እና ዴቢት',
    tabCardSub: 'ቪዛ፣ ማስተርካርድ እና የአገር ውስጥ',
    tabBank: 'የባንክ ማስተላለፍ',
    tabBankSub: 'ቀጥታ የንግድ ባንክ',
    tabQr: 'የQR ኮድ ክፍያ',
    tabQrSub: 'በስልክ ካሜራ ቅኝት',
    orderRef: 'የትዕዛዝ ቁጥር',
    description: 'ዝርዝር',
    totalToPay: 'ጠቅላላ ክፍያ',
    timeLeft: 'ቀሪ',
    acceptedMethods: 'ተቀባይነት ያላቸው የክፍያ አማራጮች:',
    nameLabel: 'የከፋይ ሙሉ ስም',
    namePlaceholder: 'ምሳሌ፦ አበበ ከበደ',
    nameError: 'የከፋይ ሙሉ ስም ማስገባት ግዴታ ነው (ቢያንስ 2 ፊደላት)።',
    phoneLabel: 'የከፋይ ሞባይል ስልክ ቁጥር',
    emailLabel: 'የኢሜይል አድራሻ',
    emailPlaceholder: 'ምሳሌ፦ abebe@example.com (አማራጭ)',
    emailError: 'እባክዎ ትክክለኛ የኢሜይል አድራሻ ያስገቡ።',
    phoneHintTelebirr: 'በ09 ወይም በ9 የሚጀምር የኢትዮ ቴሌኮም ስልክ ቁጥር ያስገቡ።',
    phoneHintMpesa: 'በ07 ወይም በ7 የሚጀምር የሳፋሪኮም ስልክ ቁጥር ያስገቡ።',
    phoneHintCbe: 'የኢትዮ ቴሌኮም (09/9) ወይም የሳፋሪኮም (07/7) ስልክ ቁጥር ያስገቡ።',
    cardNameLabel: 'የካርድ ባለቤት ስም',
    cardNamePlaceholder: 'ምሳሌ፦ አበበ ቢቂላ',
    cardNumberLabel: 'የካርድ ቁጥር',
    cardExpiryLabel: 'የማብቂያ ቀን',
    cardCvvLabel: 'ሲቪቪ (CVV)',
    bankAccountLabel: 'የባንክ ሂሳብ ቁጥር',
    bankAccountPlaceholder: '1000 1234 5678 9',
    qrPrompt: 'ሙሉውን የQR ኮድ ለማየትና ለመቃኘት ከታች ያለውን "ክፍያውን አጠናቅቅ" ይጫኑ።',
    payButton: 'ክፍያውን አጠናቅቅ',
    processing: 'ክፍያው እየተረጋገጠ ነው...',
    cancelReturn: 'ሰርዝና ወደ ነጋዴው ተመለስ',
    securedBy: 'በPCI-DSS የጸደቀ • በ256-ቢት SSL የተመሰጠረ • በALL-Tech Payment የተደገፈ',
    sessionExpiredTitle: 'የክፍያ ክፍለ-ጊዜው አልቋል',
    sessionExpiredDesc: 'ለደህንነት ሲባል ይህ የክፍያ ክፍለ-ጊዜ አብቅቷል። እባክዎን ወደ ነጋዴው ተመልሰው አዲስ ክፍያ ይጀምሩ።',
    reloadPage: 'እንደገና ጫን',
    ussdTitle: 'ክፍያውን በሞባይልዎ ያጽድቁ',
    ussdPrompt: 'እባክዎን ሞባይል ስልክዎን ይመልከቱ እና ክፍያውን ለማረጋገጥ የሚስጥር ቁጥርዎን (PIN) ያስገቡ።',
    cancelWaiting: 'ይቅርና ተመለስ'
  }
};
