import { expect, it } from 'vitest'
import { getSymptomLabel, getTriggerLabel } from '../referenceLabels'

it('translates symptoms', () => expect(getSymptomLabel('Nausea')).toBe('Тошнота'))
it('translates caffeine', () => expect(getTriggerLabel('Caffeine')).toBe('Кофеин'))
it('translates excess sleep', () => expect(getTriggerLabel('ExcessSleep')).toBe('Избыточный сон'))
it('translates sleep schedule changes', () => expect(getTriggerLabel('ChangeSleepSchedule')).toBe('Изменение режима сна'))
it('preserves unknown reference names', () => {
  expect(getSymptomLabel('Unknown')).toBe('Unknown')
  expect(getTriggerLabel('Unknown')).toBe('Unknown')
})
