#pragma once
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#else
#include <arpa/inet.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <unistd.h>
#endif
#include <stdexcept>
#include <string>

namespace openbrutal {
// A connected loopback pair accepts datagrams only from its peer.
class Loopback {
#ifdef _WIN32
  struct Winsock {
    Winsock() {
      WSADATA data;
      if (WSAStartup(MAKEWORD(2, 2), &data) != 0)
        throw std::runtime_error("WSAStartup");
    }
    ~Winsock() { WSACleanup(); }
  } winsock;
  using Handle = SOCKET;
  static constexpr Handle invalid = INVALID_SOCKET;
  using Length = int;
#else
  using Handle = int;
  static constexpr Handle invalid = -1;
  using Length = socklen_t;
#endif
  struct Socket {
    Handle fd = ::socket(AF_INET, SOCK_DGRAM, 0);
    Socket() {
      if (fd == invalid)
        throw std::runtime_error("UDP socket");
    }
    Socket(const Socket &) = delete;
    Socket &operator=(const Socket &) = delete;
    ~Socket() {
#ifdef _WIN32
      closesocket(fd);
#else
      ::close(fd);
#endif
    }
    sockaddr_in local() {
      sockaddr_in addr{};
      addr.sin_family = AF_INET;
      addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
      Length len = sizeof(addr);
      auto *ptr = reinterpret_cast<sockaddr *>(&addr);
      if (::bind(fd, ptr, len) != 0 || getsockname(fd, ptr, &len) != 0)
        throw std::runtime_error("UDP bind");
      return addr;
    }
    void peer(const sockaddr_in &addr) {
      if (::connect(fd, reinterpret_cast<const sockaddr *>(&addr),
                    sizeof(addr)) != 0)
        throw std::runtime_error("UDP connect");
    }
  } tx, rx;

public:
  Loopback() {
    auto a = tx.local(), b = rx.local();
    tx.peer(b);
    rx.peer(a);
#ifdef _WIN32
    DWORD timeout = 2000;
#else
    timeval timeout{2, 0};
#endif
    if (setsockopt(rx.fd, SOL_SOCKET, SO_RCVTIMEO,
                   reinterpret_cast<const char *>(&timeout),
                   sizeof(timeout)) != 0)
      throw std::runtime_error("UDP timeout setup");
  }
  std::string exchange(const std::string &packet) {
    if (packet.empty() || packet.size() > 752)
      throw std::invalid_argument("packet size");
    int size = static_cast<int>(packet.size());
    if (::send(tx.fd, packet.data(), size, 0) != size)
      throw std::runtime_error("UDP send");
    char buffer[753];
    auto count = ::recv(rx.fd, buffer, sizeof(buffer), 0);
    if (count != size)
      throw std::runtime_error("UDP receive");
    return {buffer, static_cast<size_t>(count)};
  }
};
} // namespace openbrutal
