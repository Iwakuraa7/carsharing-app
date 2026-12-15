import { useSession } from '@/auth/session';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';

/** Placeholder until the car map (roadmap step 2). */
export default function HomeScreen() {
  const fullName = useSession((s) => s.user?.fullName);
  const firstName = fullName?.split(' ')[0];

  return (
    <Screen title={firstName ? `Hi, ${firstName}!` : 'Hi!'} subtitle="Your account is verified.">
      <Notice title="Coming next" message="The map with available cars nearby will appear here." />
    </Screen>
  );
}
