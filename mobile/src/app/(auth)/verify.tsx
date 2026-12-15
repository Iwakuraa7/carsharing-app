import { useLocalSearchParams } from 'expo-router';
import { useEffect, useState } from 'react';

import { requestOtp, verifyOtp } from '@/api/auth';
import { errorMessage } from '@/api/client';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { TextField } from '@/components/ui/text-field';
import { formatPhone } from '@/utils/format';

const CODE_LENGTH = 6;

function secondsUntil(iso: string | undefined, now: number) {
  if (!iso) return 0;
  return Math.max(0, Math.ceil((new Date(iso).getTime() - now) / 1000));
}

export default function VerifyScreen() {
  const params = useLocalSearchParams<{ phone: string; resendAt?: string; devCode?: string }>();
  const phone = params.phone;

  const [code, setCode] = useState('');
  const [devCode, setDevCode] = useState(params.devCode || null);
  const [resendAt, setResendAt] = useState(params.resendAt);
  const [now, setNow] = useState(() => Date.now());
  const [verifying, setVerifying] = useState(false);
  const [resending, setResending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Tick once a second so the "Send a new code in Ns" countdown updates.
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  const secondsLeft = secondsUntil(resendAt, now);

  async function submit(value: string) {
    if (value.length !== CODE_LENGTH || verifying) return;
    setVerifying(true);
    setError(null);
    try {
      // On success the session is saved and the root layout switches to onboarding / the app.
      await verifyOtp(phone, value);
    } catch (e) {
      setError(errorMessage(e));
      setCode('');
      setVerifying(false);
    }
  }

  async function resend() {
    setResending(true);
    setError(null);
    try {
      const response = await requestOtp(phone);
      setResendAt(response.resendAvailableAt);
      setNow(Date.now());
      setDevCode(response.devCode);
      setCode('');
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setResending(false);
    }
  }

  return (
    <Screen
      title="Enter the code"
      subtitle={`We sent a ${CODE_LENGTH}-digit code to ${formatPhone(phone)}.`}
      footer={
        <Button
          variant="ghost"
          title={secondsLeft > 0 ? `Send a new code in ${secondsLeft}s` : 'Send a new code'}
          disabled={secondsLeft > 0}
          loading={resending}
          onPress={resend}
        />
      }>
      <TextField
        value={code}
        onChangeText={(text) => {
          const digits = text.replace(/\D/g, '').slice(0, CODE_LENGTH);
          setCode(digits);
          setError(null);
          if (digits.length === CODE_LENGTH) submit(digits);
        }}
        placeholder="••••••"
        keyboardType="number-pad"
        textContentType="oneTimeCode"
        autoComplete="sms-otp"
        autoFocus
        maxLength={CODE_LENGTH}
        editable={!verifying}
        style={{ fontSize: 28, letterSpacing: 12, textAlign: 'center' }}
        accessibilityLabel="SMS code"
      />

      {verifying && <Button title="Checking…" loading disabled />}
      {error && <Notice tone="danger" message={error} />}

      {devCode && (
        <Notice
          title="Development mode"
          message={`No real SMS is sent yet. Your code is ${devCode} (also printed in the backend log).`}
        />
      )}
      {devCode && !verifying && (
        <Button
          variant="secondary"
          title="Use development code"
          onPress={() => {
            setCode(devCode);
            submit(devCode);
          }}
        />
      )}
    </Screen>
  );
}
