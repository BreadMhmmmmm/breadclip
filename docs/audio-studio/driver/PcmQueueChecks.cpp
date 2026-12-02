#include "BreadClipPcmQueue.h"

#include <array>
#include <cassert>
#include <deque>
#include <iostream>
#include <random>

int main()
{
    using Queue = BreadClipPcmQueue;
    constexpr unsigned frame = Queue::FrameBytes;
    constexpr unsigned capacity = Queue::Capacity;
    Queue queue;
    std::array<unsigned char, capacity + 2 * frame> input{};
    for (unsigned i = 0; i < input.size(); ++i)
        input[i] = static_cast<unsigned char>(1 + i % 251);

    std::array<unsigned char, capacity + 2 * frame> output{};
    queue.Write(input.data(), capacity - frame);
    queue.Read(output.data(), capacity - 2 * frame);
    assert(memcmp(output.data(), input.data(), capacity - 2 * frame) == 0);

    queue.Write(input.data(), 3 * frame);
    queue.Read(output.data(), 5 * frame);
    assert(memcmp(output.data(), input.data() + capacity - 2 * frame, frame) == 0);
    assert(memcmp(output.data() + frame, input.data(), 3 * frame) == 0);
    for (unsigned i = 4 * frame; i < 5 * frame; ++i)
        assert(output[i] == 0);

    queue.Write(input.data(), capacity);
    queue.Write(input.data() + capacity, frame);
    queue.Read(output.data(), capacity);
    assert(memcmp(output.data(), input.data() + frame, capacity) == 0);

    queue.Write(input.data(), static_cast<unsigned>(input.size()));
    queue.Read(output.data(), capacity);
    assert(memcmp(output.data(), input.data() + 2 * frame, capacity) == 0);

    queue.Write(input.data(), 3 * frame);
    queue.Discard(frame);
    queue.Read(output.data(), frame);
    assert(memcmp(output.data(), input.data() + frame, frame) == 0);
    queue.Clear();
    queue.Read(output.data(), 2 * frame);
    for (unsigned i = 0; i < 2 * frame; ++i)
        assert(output[i] == 0);

    // Equal render and capture rates still need headroom when callbacks arrive in batches.
    constexpr unsigned period = Queue::BytesPerSecond / 100;
    queue.Clear();
    queue.Write(input.data(), period);
    queue.Read(output.data(), 2 * period);
    queue.Write(input.data() + period, period);
    assert(memcmp(output.data(), input.data(), period) == 0);
    for (unsigned i = period; i < 2 * period; ++i)
        assert(output[i] == 0);
    queue.Read(output.data(), period);
    assert(memcmp(output.data(), input.data() + period, period) == 0);
    std::cout << "PASS: capture ahead of render inserts silence despite equal aggregate movement.\n";

    queue.Clear();
    constexpr unsigned reserve = Queue::CaptureReserveBytes;
    queue.Write(input.data(), reserve - frame);
    assert(!queue.CaptureReady());
    assert(queue.BytesQueued() == reserve - frame);
    queue.Write(input.data() + reserve - frame, frame);
    assert(queue.CaptureReady());
    queue.Read(output.data(), reserve + frame);
    assert(memcmp(output.data(), input.data(), reserve) == 0);
    for (unsigned i = reserve; i < reserve + frame; ++i)
        assert(output[i] == 0);
    queue.Write(input.data(), frame);
    assert(queue.CaptureReady());
    queue.Read(output.data(), frame);
    assert(memcmp(output.data(), input.data(), frame) == 0);
    queue.Clear();
    assert(!queue.CaptureReady());
    std::cout << "PASS: capture reserve preserves queued PCM and resets on clear.\n";

    std::mt19937 random(0x4252434c);
    std::deque<unsigned char> reference;
    for (unsigned step = 0; step < 10000; ++step)
    {
        const auto bytes = static_cast<unsigned>(random() % (input.size() / frame + 1) * frame);
        switch (random() % 8)
        {
        case 0:
            reference.clear();
            queue.Clear();
            break;
        case 1:
            queue.Discard(bytes);
            for (unsigned i = 0; i < bytes && !reference.empty(); ++i)
                reference.pop_front();
            break;
        case 2:
        case 3:
        case 4:
            output.fill(0xff);
            queue.Read(output.data(), bytes);
            for (unsigned i = 0; i < bytes; ++i)
            {
                const auto expected = reference.empty() ? 0 : reference.front();
                assert(output[i] == expected);
                if (!reference.empty())
                    reference.pop_front();
            }
            if (bytes < output.size())
                assert(output[bytes] == 0xff);
            break;
        default:
            for (unsigned i = 0; i < bytes; ++i)
                input[i] = static_cast<unsigned char>(1 + random() % 254);
            queue.Write(input.data(), bytes);
            reference.insert(reference.end(), input.data(), input.data() + bytes);
            while (reference.size() > capacity)
                reference.pop_front();
            break;
        }
    }

    std::cout << "PASS: 10000 mixed PCM queue operations matched the reference FIFO.\n";
    std::cout << "PASS: PCM queue order, wraparound, overflow, underrun, discard, clear\n";
}
