import type { DocumentType } from '@/api/types';

export const DOCUMENTS: { type: DocumentType; title: string; hint: string }[] = [
  { type: 'IdCardFront', title: 'ID card — front', hint: 'The side with your photo' },
  { type: 'IdCardBack', title: 'ID card — back', hint: 'The side with your address' },
  { type: 'DriverLicenseFront', title: "Driver's licence — front", hint: 'Photo, name and categories visible' },
  { type: 'DriverLicenseBack', title: "Driver's licence — back", hint: 'Category B and issue dates visible' },
  { type: 'Selfie', title: 'Selfie with your ID', hint: 'Hold your ID card next to your face' },
];
