import { useInfiniteQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { ActivityIndicator, FlatList, Platform, Pressable, RefreshControl, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { errorMessage } from '@/api/client';
import { getMyRentals, TRIPS_KEY, TRIPS_PAGE_SIZE, type Rental } from '@/api/rentals';
import { ThemedText } from '@/components/themed-text';
import { ThemedView } from '@/components/themed-view';
import { Notice } from '@/components/ui/notice';
import { BottomTabInset, MaxContentWidth, Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDuration, formatSom } from '@/utils/rental';

/** Trip history: every booking, newest first, a page at a time. Tap one for its receipt. */
export default function TripsScreen() {
  const trips = useInfiniteQuery({
    queryKey: TRIPS_KEY,
    queryFn: ({ pageParam }) => getMyRentals(pageParam),
    initialPageParam: 1,
    getNextPageParam: (last, pages) => (last.length === TRIPS_PAGE_SIZE ? pages.length + 1 : undefined),
  });
  const items = trips.data?.pages.flat() ?? [];

  return (
    <ThemedView style={styles.flex}>
      <SafeAreaView style={styles.flex} edges={['top']}>
        <FlatList
          data={items}
          keyExtractor={(r) => r.id}
          renderItem={({ item }) => <TripRow rental={item} />}
          contentContainerStyle={styles.content}
          ItemSeparatorComponent={() => <View style={{ height: Spacing.two }} />}
          onEndReachedThreshold={0.5}
          onEndReached={() => trips.hasNextPage && !trips.isFetchingNextPage && trips.fetchNextPage()}
          refreshControl={<RefreshControl refreshing={trips.isRefetching} onRefresh={() => void trips.refetch()} />}
          ListHeaderComponent={
            <View style={styles.header}>
              <ThemedText type="subtitle">Trips</ThemedText>
              {trips.isError && <Notice tone="danger" message={errorMessage(trips.error)} />}
            </View>
          }
          ListEmptyComponent={
            trips.isPending ? (
              <ActivityIndicator />
            ) : (
              <ThemedText themeColor="textSecondary">No trips yet. Book a car on the map to start.</ThemedText>
            )
          }
          ListFooterComponent={trips.isFetchingNextPage ? <ActivityIndicator style={{ margin: Spacing.three }} /> : undefined}
        />
      </SafeAreaView>
    </ThemedView>
  );
}

const dateTime = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });

function TripRow({ rental }: { rental: Rental }) {
  const theme = useTheme();
  const { car } = rental;
  const tripSeconds = rental.drivingSeconds + rental.parkingSeconds;
  const owes = rental.payment.status === 'Unpaid';
  const cancelled = rental.status === 'Cancelled';
  const active = !rental.endedAt;

  const subtitle = active
    ? 'In progress'
    : cancelled
      ? rental.cancellationReason === 'ReservationExpired'
        ? 'Reservation expired'
        : 'Booking cancelled'
      : [formatDuration(tripSeconds), rental.distanceKm !== null ? `${rental.distanceKm} km` : null]
          .filter(Boolean)
          .join(' · ');

  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${car.make} ${car.model}, ${dateTime.format(new Date(rental.reservedAt))}`}
      onPress={() => router.push({ pathname: '/trip/[id]', params: { id: rental.id } })}
      style={({ pressed }) => [styles.row, { backgroundColor: theme.backgroundElement, opacity: pressed ? 0.7 : 1 }]}>
      <View style={{ flex: 1, gap: Spacing.half }}>
        <ThemedText type="smallBold" numberOfLines={1}>{`${car.make} ${car.model}`}</ThemedText>
        <ThemedText type="small" themeColor="textSecondary" numberOfLines={1}>
          {`${dateTime.format(new Date(rental.reservedAt))} · ${subtitle}`}
        </ThemedText>
      </View>
      <View style={{ alignItems: 'flex-end', gap: Spacing.half }}>
        <ThemedText type="smallBold" style={{ fontVariant: ['tabular-nums'] }}>
          {formatSom(rental.priceTyiyn)}
        </ThemedText>
        {owes && (
          <ThemedText type="small" style={{ color: theme.danger }}>
            Unpaid
          </ThemedText>
        )}
        {rental.payment.refundedTyiyn > 0 && (
          <ThemedText type="small" style={{ color: theme.success }}>
            {`−${formatSom(rental.payment.refundedTyiyn)}`}
          </ThemedText>
        )}
      </View>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  flex: { flex: 1 },
  content: {
    padding: Spacing.four,
    // On the web the tab bar floats over the top of the screen.
    paddingTop: Platform.OS === 'web' ? 88 : Spacing.four,
    paddingBottom: BottomTabInset + Spacing.four,
    width: '100%',
    maxWidth: MaxContentWidth,
    alignSelf: 'center',
  },
  header: { gap: Spacing.three, marginBottom: Spacing.three },
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: Spacing.three,
    padding: Spacing.three,
    borderRadius: Spacing.three,
  },
});
