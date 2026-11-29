#include "BreadClipPcmQueue.h"

#include <array>
#include <cassert>
#include <iostream>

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

    std::cout << "PASS: PCM queue order, wraparound, overflow, underrun, discard, clear\n";
}
