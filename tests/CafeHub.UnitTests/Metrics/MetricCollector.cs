using System.Diagnostics.Metrics;
using CafeHub.Infrastructure.Metrics;

namespace CafeHub.UnitTests.Metrics
{
    internal sealed class MetricCollector : IDisposable
    {
        private readonly MeterListener listener = new();
        private readonly List<Instrument> instruments = [];
        private readonly List<Measurement> measurements = [];

        public MetricCollector(string? instrumentName = null)
        {
            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name != ApplicationMetrics.MeterName
                    || (instrumentName is not null && instrument.Name != instrumentName))
                {
                    return;
                }

                instruments.Add(instrument);
                meterListener.EnableMeasurementEvents(instrument);
            };
            listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
                measurements.Add(new Measurement(
                    instrument.Meter.Name, instrument.Name, value, Copy(tags))));
            listener.SetMeasurementEventCallback<double>((instrument, value, tags, state) =>
                measurements.Add(new Measurement(
                    instrument.Meter.Name, instrument.Name, value, Copy(tags))));
            listener.Start();
        }

        public IReadOnlyList<Instrument> Instruments => instruments;

        public IReadOnlyList<Measurement> Measurements => measurements;

        public Measurement Single(string instrumentName) =>
            Assert.Single(measurements, measurement => measurement.Name == instrumentName);

        public IReadOnlyList<Measurement> All(string instrumentName) =>
            measurements.Where(measurement => measurement.Name == instrumentName).ToArray();

        public void Dispose() => listener.Dispose();

        public readonly record struct Measurement(
            string Meter,
            string Name,
            double Value,
            IReadOnlyDictionary<string, object?> Tags);

        private static IReadOnlyDictionary<string, object?> Copy(
            ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
            tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value);
    }
}
